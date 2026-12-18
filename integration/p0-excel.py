"""Read only the synthetic API downloads. No Office or third-party libraries."""
import json
import sys
from datetime import date
from decimal import Decimal
from pathlib import Path
from xml.etree import ElementTree as ET
from zipfile import ZipFile

NS = "{http://schemas.openxmlformats.org/spreadsheetml/2006/main}"


def read_book(path):
    with ZipFile(path) as z:
        assert z.testzip() is None
        book = ET.fromstring(z.read("xl/workbook.xml"))
        assert [s.get("name") for s in book.iter(NS+"sheet")] == ["Hóa đơn", "Hàng hóa"]
        strings = []
        if "xl/sharedStrings.xml" in z.namelist():
            strings = ["".join(s.itertext()) for s in ET.fromstring(z.read("xl/sharedStrings.xml"))]
        sheets = []
        for i in (1, 2):
            root = ET.fromstring(z.read(f"xl/worksheets/sheet{i}.xml"))
            cells = {}
            for cell in root.iter(NS+"c"):
                kind = cell.get("t", "n")
                value = cell.findtext(NS+"v")
                if kind == "inlineStr":
                    value = "".join(cell.find(NS+"is").itertext())
                elif kind == "s":
                    value = strings[int(value)]
                elif value and kind == "n":
                    value = Decimal(value)
                cells[cell.get("r")] = (value, cell.findtext(NS+"f"))
            sheets.append(cells)
        return sheets


def row(sheet, number):
    return [sheet[col+str(number)][0] for col in "ABCDEFGHIJ"]


def compare_sample(sample, actual, expected):
    # Vendor and item labels are deliberately synthetic. Compare identifiers, order and values.
    sample_sheets = read_book(sample)
    live_sheets = read_book(actual)
    bills, lines, net, vat, gross = expected
    for sheets in [sample_sheets, live_sheets]:
        assert tuple(sheets[0][cell][0] for cell in ("C4","F4","H4","J4")) == (bills,net,vat,gross)
        assert sum(key.startswith("A") and int(key[1:])>=7 for key in sheets[0]) == bills
        assert sum(key.startswith("A") and int(key[1:])>=5 for key in sheets[1]) == lines+1
    for index, start, count, columns in [(0,7,bills,"ABCEGHIJ"),(1,5,lines,"ABCGHIJ")]:
        for n in range(start, start+count):
            for col in columns:
                addr = col+str(n)
                assert sample_sheets[index][addr][0] == live_sheets[index][addr][0], (sample, index, addr)
    print("PASS HTML and API",sample.name,expected)


def check(path, invoices, template):
    heads, goods = read_book(path)
    assert row(heads, 6) == row(template[0], 6)
    assert row(goods, 4) == row(template[1], 4)
    bills = sorted(invoices, key=lambda b: (b["date"], int(b["number"]), b["series"], b["sellerTax"]))
    total = lambda key: sum(b[key] for b in bills)
    end = max(500, len(bills)+6)
    assert heads["C4"] == (len(bills), f"COUNTA(A7:A{end})")
    for cell, key, col in [("F4", "net", "H"), ("H4", "vat", "I"), ("J4", "total", "J")]:
        assert heads[cell] == (total(key), f"SUM({col}7:{col}{end})"), (path, cell)
    line = 5
    for n, b in enumerate(bills, 7):
        days = (date.fromisoformat(b["date"])-date(1899,12,30)).days
        assert row(heads,n) == [b["number"], b["series"], days, b["seller"], b["sellerTax"],
                                b["buyer"]["name"], b["buyer"]["mst"], b["net"], b["vat"], b["total"]], (path,n)
        assert heads[f"J{n}"][1] == f'IF(AND(H{n}="",I{n}=""),"",SUM(H{n}:I{n}))'
        assert not any(heads[f"{c}{n}"][1] for c in "ABCDEFG")
        for k, x in enumerate(b["items"],1):
            assert row(goods,line) == [b["number"], b["series"], k, x["code"], x["name"], "Cái",
                                       x["qty"], x["price"], x["amount"], Decimal(x["tax"])/100], (path,line)
            assert not any(goods[f"{c}{line}"][1] for c in "ABCDEF")
            if x.get("discount"):
                assert goods[f"I{line}"][1] is None
            else:
                assert f"G{line}*H{line}" in goods[f"I{line}"][1]
            line += 1
    assert max(int(a[1:]) for a in heads) == len(bills)+6
    assert max(int(a[1:]) for a in goods) == line
    qty = sum(x["qty"] for b in bills for x in b["items"])
    assert goods[f"G{line}"] == (qty, f"SUM(G5:G{line-1})")
    assert goods[f"I{line}"] == (total("net"), f"SUM(I5:I{line-1})")
    print("PASS",path.name,len(bills),line-5,total("net"),total("vat"),total("total"))


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Run without -O so that checks are enabled")
    root = Path(sys.argv[1])
    template = read_book(Path(__file__).resolve().parents[1]/"app/InvoiceTemplate.xlsx")
    data = json.loads((root/"expected.json").read_text(encoding="utf-8"))
    for name in ("inbox", "history", "concurrent", "browser"):
        data[name] = data["all"]
    data["product"] = data["all"][:1]
    for name, rows in data.items():
        check(root/(name+".xlsx"), rows, template)
    if len(sys.argv)>2:
        for filename, expected in [("demo.xlsx",(46,75,338570000,29764400,368334400)),
                                   ("subset.xlsx",(5,8,87490000,7660800,95150800))]:
            compare_sample(Path(sys.argv[2])/filename,root/filename,expected)
