"""Assert that the documentation exposes the APIs used by the isolated consumer."""
from collections import Counter
import json
from pathlib import Path
import sys

root = Path(sys.argv[1])
index = json.loads((root / "html/search-index.json").read_bytes())
expected = {
    "NetTopologySuite.IO.WKTReader": {"WKTReader()", "Read(string "},
    "NetTopologySuite.Geometries.Geometry": {
        " Area ", " IsValid ", " Contains(Geometry ", " Intersection(Geometry ",
        " Union(Geometry ", " Distance(Geometry ",
    },
}
for owner, fragments in expected.items():
    entries = [item for item in index if item["scope"] == owner and not item["obsolete"]]
    for fragment in sorted(fragments):
        hit, = [item for item in entries if fragment in item["signature"]]
        assert hit["summary"] and (root / "html" / hit["url"].split("#")[0]).is_file(), fragment

data = json.loads((root / "json/api.json").read_bytes())
assert data["state"] == "Success"
assert data["framework"] == "netstandard2.1" and data["configuration"] == "Release"
assert "2.1" in data["projects"][0]["targetFramework"]
assert len(data["types"]) >= 500
members = [m for t in data["types"] for m in t["members"]]
assert len(members) >= 4000
diagnostics = Counter(d["code"] for d in data["diagnostics"])
print("Diagnostic counts", diagnostics)
assert not diagnostics["CDID001"]
print("PASS: external public signatures, summaries, links and target framework.")
