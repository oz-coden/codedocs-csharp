"""Exercise installed commands outside the project, with no solution or configuration nearby."""
import json
import subprocess
import tempfile
from pathlib import Path

from verify_snapshot import missing_summaries


def check(tool, root, cases):
    with tempfile.TemporaryDirectory() as folder:
        here = Path(folder)
        # An invalid build configuration must not affect snapshot-only commands.
        (here / "codedocs.json").write_text("{", encoding="utf-8")

        def invoke(*args, code=0, data=None):
            proc = subprocess.run([str(tool), *map(str, args)], cwd=here, input=data, capture_output=True, text=True, timeout=60)
            assert proc.returncode == code, (args, proc.returncode, proc.stderr, proc.stdout[:500])
            return proc.stdout

        def query(*args):
            return json.loads(invoke(*args, "--json"))

        original = root / "docs"
        types = json.loads((original / "json/api.json").read_bytes())["types"]
        symbols = [s for t in types for s in [t, *t["members"]]]
        index = json.loads((original / "html/search-index.json").read_bytes())
        site_missing = set(missing_summaries(symbols, index))
        html = here / "offline"
        subprocess.run([str(tool), "build", str(root / "Catalog.csproj"), "--configuration", "Release",
                        "--framework", "net10.0", "--format", "html", "-o", str(html)], cwd=root, check=True)
        assert (html / "assets/lookup.json.br").is_file()
        for path in (original, html):
            for expression, expected in cases:
                page = query("search", path, expression)
                assert [x["name"] for x in page["results"]] == expected, (expression, page)
            assert query("search", path, "kind:constructor returns:void")["total"] == 0
            assert query("search", path, "kind:method", "--implicit", "only")["total"] == 0
            assert query("search", path, "kind:constructor", "--implicit", "only")["total"] >= 1
            assert query("search", path, "kind:constructor", "--implicit", "exclude")["total"] == 0
            hit, = query("search", path, "name:Related")["results"]
            assert hit["kind"] == "Property"
            assert query("search", path, "kind:" + hit["kind"])["total"] > 0
            detail = query("show", path, hit["id"])["detail"]
            context = 'Range [left, right) & "bounds".'
            assert detail["declaringType"]["id"] == hit["typeId"]
            assert detail["declaringType"]["summary"] == context and detail["symbol"]["summary"] == ""
            assert detail["returns"] == "Other" and detail["fullReturns"] == "Catalog.Other"
            target = query("show", path, "Catalog.Other", "--limit", 1)
            assert target["detail"]["declaringType"] is None
            assert len(target["results"]) == 1 and target["total"] > 1
            target_id = target["detail"]["symbol"]["id"]
            assert target_id in detail["references"]
            uses = query("uses", path, target_id)
            assert any(r["symbol"]["id"] == hit["id"] and "PropertyType" in r["reasons"] for r in uses["results"])
            text = invoke("show",path,"Catalog.Book.Title")
            assert text.count(context) == 1 and "Display label" in text and "Related" not in text
            counts = query("coverage", path)
            assert "missing" not in counts["detail"] and counts["detail"]["documented"] > 0
            report = query("coverage", path, "--missing")
            missing = report["detail"]["missing"]
            assert {item["id"] for item in missing} == site_missing
            assert counts["results"] == report["results"]
            assert len(missing) == counts["detail"]["count"] - counts["detail"]["documented"]
            assert missing == query("search", path, "documented:false", "--implicit", "exclude", "--limit", 1000)["results"]
            assert hit in missing and not any(m["isImplicitlyDeclared"] for m in missing)
            assert not any(m["kind"] == "Class" and m["name"] == "Gateway" for m in missing)
            tokens = query("search", path, "kind:method name:Take")["results"]
            assert len(tokens) == 2 and len({t["signature"] for t in tokens}) == 2
            for item in tokens:
                method = query("show", path, item["id"])["detail"]
                assert method["parameters"][0]["fullType"] in item["signature"]
                assert method["declaringType"]["summary"] == "Accepts tokens from either side."
            assert hit["id"] in invoke("coverage", path, "--missing")
            implicit = query("coverage", path, "--missing", "--implicit", "only")["detail"]["missing"]
            assert implicit and all(m["isImplicitlyDeclared"] for m in implicit)
            invoke("search",path,"Book","--missing",code=3)
            assert query("search", path, "kind:method", "--offset", "200")["results"] == []
            invoke("show",path,"Catalog.Book.Find",code=3)
            invoke("search",path,"unknown:test",code=3)
            invoke("search",path,"name:/[/",code=3)
        release = query("search", html, "Book")
        assert release["configuration"] == "Release" and release["framework"] == "net10.0"
        source = original / "json/api.json"
        assert query("diff", source, source)["total"] == 0
        updated = json.loads(source.read_bytes())
        book = next(t for t in updated["types"] if t["name"] == "Book")
        title = next(m for m in book["members"] if m["name"] == "Title")
        title["declaration"][0]["text"] += " /* presentation only */"
        changed = here / "updated.json"
        changed.write_text(json.dumps(updated),encoding="utf-8")
        assert query("diff",source,changed)["total"] == 0
        title["valueType"]["qualifiedName"] = "Other.Title"
        changed.write_text(json.dumps(updated),encoding="utf-8")
        diff = query("diff",source,changed)
        assert diff["total"] == 1 and diff["results"][0]["change"] == "changed", diff
        assert diff["results"][0]["after"]["contract"] == {"valueType": "Other.Title"}
        updated["state"] = "Partial"
        changed.write_text(json.dumps(updated),encoding="utf-8")
        assert json.loads(invoke("search",changed,"Book","--json",code=2))["state"] == "Partial"
        assert "WARNING: incomplete compilation" in invoke("coverage",changed,"--missing",code=2)
        changed.write_text('{"schemaVersion":99}',encoding="utf-8")
        invoke("coverage",changed,code=3)
        messages = [
            {"id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","clientInfo":{"name":"ci","version":"1"},"capabilities":{}}},
            {"method":"notifications/initialized"},
            {"id":2,"method":"tools/list"},
            {"id":3,"method":"tools/call","params":{"name":"search","arguments":{"query":"name:Related"}}},
            {"id":4,"method":"tools/call","params":{"name":"show","arguments":{"id":hit["id"]}}},
            {"id":5,"method":"tools/call","params":{"name":"uses","arguments":{"id":target_id}}},
            {"id":6,"method":"tools/call","params":{"name":"show","arguments":{"id":"test","path":"unrelated"}}},
            {"id":7,"method":"ping"},
            {"id":8,"method":"tools/call","params":{"name":"search","arguments":{"query":"documented:false name:Related"}}}
        ]
        payload = "".join(json.dumps(dict(jsonrpc="2.0",**m))+"\n" for m in messages)
        replies = [json.loads(s) for s in invoke("mcp",html,data=payload).splitlines()]
        assert [r["id"] for r in replies] == list(range(1,9))
        assert [t["name"] for t in replies[1]["result"]["tools"]] == ["search","show","uses"]
        for r in replies[2:5]:
            assert hit["id"] in r["result"]["content"][0]["text"]
        assert json.loads(replies[3]["result"]["content"][0]["text"])["detail"] == detail
        assert json.loads(replies[7]["result"]["content"][0]["text"])["results"] == [hit]
        assert replies[5]["error"]["code"] == -32602 and replies[6]["result"] == {}
        print("PASS: offline and JSON search, details, uses, coverage, diff and read-only MCP.")
