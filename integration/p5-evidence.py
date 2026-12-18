"""Independent checks on synthetic P5 downloads. Never open a live workbook."""
import csv
import json
import runpy
import sys
from pathlib import Path

if not __debug__:
    raise RuntimeError("Run without -O so that checks are enabled")
tools = runpy.run_path(str(Path(__file__).with_name("p0-excel.py")))
read = tools["read_book"]
template = read(Path(__file__).resolve().parents[1] / "app/InvoiceTemplate.xlsx")
root = Path(sys.argv[1])
records = []
proofs = {}
workbooks = {}
for stage in ("before", "after", "restore", "rollback"):
    folder = root / stage
    expected = json.loads((folder / "expected.json").read_text(encoding="utf-8"))
    proofs[stage] = proof = json.loads((folder / "proof.json").read_text(encoding="utf-8"))
    workbooks[stage] = {}
    extended = stage in ("after", "restore")
    for key in (["A", "B", "retired"] if extended else ["A", "B"]):
        path = folder / (key + ".xlsx")
        tools["check"](path, expected[key], template)
        workbooks[stage][key] = read(path)
    for kind, groups in [("Công ty", {k: v["months"] for k, v in proof["summary"].items()}),
                         ("Nguồn", proof["sources"])]:
        for key, series in groups.items():
            for m in series:
                records.append([stage, kind, key] + [m[k] for k in
                                ("month", "currency", "bills", "items", "net", "vat", "gross", "differences")])
for source, target in [("before", "rollback"), ("after", "restore")]:
    assert proofs[source] == proofs[target], (source, target, "receipt mismatch")
    assert workbooks[source] == workbooks[target], (source, target, "workbook mismatch")
    print("PASS", source, target, "all receipts, cell values and formulas identical")
if len(sys.argv) == 4:
    for name, totals in [("demo.xlsx", (46, 75, 338570000, 29764400, 368334400)),
                         ("subset.xlsx", (5, 8, 87490000, 7660800, 95150800))]:
        tools["compare_sample"](Path(sys.argv[2])/name, Path(sys.argv[3])/("browser-"+name), totals)
with (root / "summary.csv").open("w", newline="", encoding="utf-8-sig") as file:
    writer = csv.writer(file)
    writer.writerow(["Mốc", "Phạm vi", "Tên", "Kỳ", "Tiền tệ", "Hóa đơn", "Dòng", "Trước thuế",
                     "Thuế", "Tổng", "Lệch tiền"])
    writer.writerows(records)
