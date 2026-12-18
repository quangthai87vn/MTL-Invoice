"""Validate synthetic company ZIP payloads with the same reader as P0/P5."""
import io
import runpy
import sys
from pathlib import Path
from zipfile import ZipFile

read = runpy.run_path(str(Path(__file__).with_name("p0-excel.py")))["read_book"]
expected = {"0000000001": (51, 80, 373900000, 33165600, 407065600),
            "0000000002-001": (1, 1, 750000, 75000, 825000)}
with ZipFile(sys.argv[1]) as archive:
    assert len(archive.namelist()) == 2
    for tax, (count, lines, net, vat, gross) in expected.items():
        name = f"MTL-{tax}-{count}HD-VND.xlsx"
        bills, goods = read(io.BytesIO(archive.read(name)))
        assert tuple(bills[k][0] for k in ("C4","F4","H4","J4")) == (count,net,vat,gross)
        assert all(bills[f"G{i}"][0] == tax for i in range(7,count+7))
        dates = [bills[f"C{i}"][0] for i in range(7,count+7)]
        assert dates == sorted(dates)
        assert goods[f"I{lines+5}"] == (net,f"SUM(I5:I{lines+4})")
        print("PASS ZIP", name, count, lines, gross)
