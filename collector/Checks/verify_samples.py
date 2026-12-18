"""Independent check for the generated synthetic Viettel samples only. Python 3.10+."""
import csv
import io
import json
import sys
import zipfile
from hashlib import sha256
from pathlib import Path
from xml.etree import ElementTree as ET


def digest(data):
    return sha256(data).hexdigest().upper()


def verify(root):
    sources = set()
    for sample in ("01-lan-dau.zip", "02-bo-sung.zip"):
        with zipfile.ZipFile(root / sample) as archive:
            for entry in archive.infolist():
                if entry.filename.endswith(".xml"):
                    sources.add(digest(archive.read(entry)))
    assert len(sources) == 11  # 10 eligible plus one wrong seller
    for count in (7, 10):
        folder = root / f"KQ-{count:02d}"
        m = json.loads((folder / "manifest.json").read_bytes())
        assert len(m["Parts"]) == 1
        assert m["Compatibility"] == "Chờ kiểm thử nhập bán ra"
        stats = m["Counts"]
        assert [stats[k] for k in ("Expected", "New", "Existing", "Missing", "Review", "Repeated", "Extras")] == (
            [10, 7, 0, 3, 1, 1, 1] if count == 7 else [10, 3, 7, 0, 0, 0, 0]
        )
        part = m["Parts"][0]
        assert part["Name"] == "MTL-VIETTEL-BANRA_0000000001-001_20260501_20260531_part001.zip"
        raw = (folder / part["Name"]).read_bytes()
        assert digest(raw) == part["Sha256"]
        hashes = set()
        totals = [0, 0, 0]
        numbers = set()
        with zipfile.ZipFile(io.BytesIO(raw)) as z:
            assert len(z.infolist()) == count
            for entry in z.infolist():
                data = z.read(entry)
                key = digest(data)
                assert entry.filename == key + ".xml" and key in sources
                hashes.add(key)
                doc = ET.fromstring(data).find(".//{*}DLHDon")
                assert doc.findtext("./{*}NDHDon/{*}NBan/{*}MST") == "0000000001-001"
                numbers.add(int(doc.findtext("./{*}TTChung/{*}SHDon")))
                for i, field in enumerate(("TgTCThue", "TgTThue", "TgTTTBSo")):
                    totals[i] += int(doc.findtext("./{*}NDHDon/{*}TToan/{*}" + field))
        assert numbers == set(range(2, count * 2 + 1, 2))
        assert totals == [100 * count, 8 * count, 108 * count]
        assert totals == [c["Xml"] for c in m["Comparison"]] == [c["Statement"] for c in m["Comparison"]]
        assert len(hashes) == count and hashes == {d["Hash"] for d in m["Details"] if d["Package"]}
        for name in ("doi-chieu.csv", "can-kiem-tra.csv"):
            with (folder / name).open(encoding="utf-8-sig", newline="") as f:
                rows = list(csv.reader(f))
            assert all(len(row) == 26 for row in rows)
            if name == "doi-chieu.csv":
                assert len(rows) == 11 and hashes == {r[15] for r in rows[1:] if r[16]}
                assert {int(r[3]) for r in rows[1:] if not r[16]} == set(range(16, 21, 2)) - numbers
        print(f"PASS {count}/10 XML, original SHA-256, seller, amount totals {totals}, ZIP, both CSVs and manifest")


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Run without -O")
    verify(Path(sys.argv[1]))
