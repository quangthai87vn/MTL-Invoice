"""Independent verifier for the synthetic 3-invoice XLSX from 'Checks sales'.
Optional desktop QA dependencies only: openpyxl and LibreOffice. Never points at the XML store.
"""
from pathlib import Path
from datetime import datetime
from zipfile import ZipFile, ZIP_DEFLATED
from decimal import Decimal
import argparse
import re
import subprocess
import tempfile
import openpyxl


def amounts(file):
    book = openpyxl.load_workbook(file, data_only=True)
    a, b = book.worksheets
    assert book.sheetnames == ["Hóa đơn", "Hàng hóa"]
    assert [a.max_row, b.max_row] == [9, 10]
    assert all(s.max_column == 10 for s in (a, b))
    assert a["C7"].value == datetime(2026, 5, 1)
    assert [a[f"A{n}"].value for n in range(7, 10)] == ["00000002", "00000003", "00000003"]
    assert a["E7"].value == "0000000001-001" and a["G8"].value is None
    assert b["C7"].value == "001" and b["D7"].value == "000012"
    assert b["J9"].value == "KCT" and b["J7"].value == .08
    for s in (a, b):
        assert not any(c.data_type == "e" for row in s for c in row)
    for s, expected in ((a, {"C4":3,"F4":632376.313,"H4":44590.025,"J4":676966.338,
                              "J7":55215.338,"J8":0,"J9":621751}),
                        (b, {"I5":51125.313,"I7":300000,"I8":206251,"I9":75000,"G10":6.75,"I10":632376.313})):
        for address, value in expected.items():
            actual = s[address].value
            assert actual is not None and abs(Decimal(str(actual))-Decimal(str(value)))<Decimal("1e-8"), (address, actual, value)
    print("PASS",file.name,"3 invoices / 5 lines, net 632376.313, VAT 44590.025, paid 676966.338")


def verify(file):
    amounts(file)
    book = openpyxl.load_workbook(file)
    a,b = book.worksheets
    assert [a.freeze_panes,b.freeze_panes] == ["A7","A5"]
    assert all(s.sheet_view.zoomScale == 85 and s.page_setup.orientation=="landscape" and str(s.page_setup.paperSize)=="9" for s in (a,b))
    assert [a.auto_filter.ref,b.auto_filter.ref] == ["A6:J500","A4:J9"]
    assert "A10:F10" in b.merged_cells and "A1:J1" in a.merged_cells and "A2:J2" in a.merged_cells
    assert {str(v.sqref) for v in b.data_validations.dataValidation if not v.showErrorMessage}=={"F5:F9","J5:J9"}
    assert a["C7"].number_format=="dd/mm/yyyy" and a["F4"].number_format=="#,##0.000"
    assert b["H5"].number_format=="#,##0.0000" and "%" in b["J7"].number_format
    assert a["C4"].value=="=COUNTA(A7:A500)" and a["J7"].value=='=IF(AND(H7="",I7=""),"",SUM(H7:I7))'
    assert "ROUND(G8*H8,0)" in b["I8"].value and b["I9"].data_type=="n"
    assert book.calculation.fullCalcOnLoad
    with ZipFile(file) as archive:
        assert archive.testzip() is None
        assert not any("externalLink" in n or "calcChain" in n for n in archive.namelist())
        assert all(b'TargetMode="External"' not in archive.read(n) for n in archive.namelist() if n.endswith(".rels"))
    print("PASS layout, formatting, formula types, CRC and no external links")


def recalc(file,office,out):
    out.mkdir(exist_ok=True,parents=True)
    # No values are changed. Omit the formula caches on a disposable copy so a successful
    # roundtrip cannot be attributed to reusing the Collector's cached numbers.
    with tempfile.TemporaryDirectory(prefix="mtl-sales-") as temp:
        root=Path(temp)
        copy=root/"recalc.xlsx"
        removed=0
        with ZipFile(file) as src, ZipFile(copy,"x",ZIP_DEFLATED) as dest:
            for name in src.namelist():
                data=src.read(name)
                if name.startswith("xl/worksheets/"):
                    data,n=re.subn(rb'(</(?:x:)?f>)<(?:x:)?v>[^<]*</(?:x:)?v>',rb'\1',data)
                    removed+=n
                dest.writestr(name,data)
        assert removed==12,removed
        for kind in ("xlsx","pdf"):
            subprocess.run([office,"-env:UserInstallation="+(root/"profile").as_uri(),"--headless","--norestore",
                            "--convert-to",kind,"--outdir",str(out),str(copy)],check=True,timeout=90,
                           creationflags=getattr(subprocess,"CREATE_NO_WINDOW",0))
        amounts(out/copy.name)
        assert (out/"recalc.pdf").stat().st_size>0
        print("PASS LibreOffice recalculated",removed,"formulas without source caches")


if __name__=="__main__":
    if not __debug__:
        raise RuntimeError("Run without -O")
    args=argparse.ArgumentParser(description=__doc__)
    args.add_argument("sample",type=Path)
    args.add_argument("--office")
    args.add_argument("--out",type=Path)
    options=args.parse_args()
    verify(options.sample)
    if options.office:
        if not options.out or options.out.exists():
            args.error("Use --out with a new temporary folder")
        recalc(options.sample,options.office,options.out.resolve())
