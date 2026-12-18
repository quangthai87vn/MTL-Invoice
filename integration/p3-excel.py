"""Check real P3 downloads against the same template and fixture as P0."""
import json
import sys
import runpy
from pathlib import Path
from zipfile import ZipFile
from io import BytesIO
if not __debug__:
    raise RuntimeError("Assertions are required")
root = Path(sys.argv[1])
tools = runpy.run_path(str(Path(__file__).with_name("p0-excel.py")))
read = tools["read_book"]
template = read(Path(__file__).resolve().parents[1]/"app/InvoiceTemplate.xlsx")
expected = json.loads((root/"expected.json").read_text(encoding="utf-8"))
for name, data in expected.items():
    tools["check"](root/(name+".xlsx"),data,template)
for key in ([] if sys.argv[2:] == ["True"] else ("demo","subset")):
    tools["check"](root/("browser-"+key+".xlsx"),expected[key],template)
heads,goods = read(root/"special.xlsx")
assert heads["J7"] == (3210001, None), heads["J7"]
assert goods["J5"][0] == "KCT" and goods["J6"][0] == 0
with ZipFile(root/"mixed.zip") as z:
    assert len(z.namelist()) == 2
    for name in z.namelist():
        sheets = read(BytesIO(z.read(name)))
        actual = sheets[0]["C4"][0]
        assert actual == (52 if name.endswith("-VND.xlsx") else 1), (name, actual)
print("PASS separate VND and USD workbooks, KCT vs zero, preserved XML paid amount")
