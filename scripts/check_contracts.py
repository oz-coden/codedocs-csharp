"""Check the published JSON contracts against the actual installed CLI."""
import json
from pathlib import Path
import subprocess
import sys
import tempfile

from jsonschema import Draft202012Validator


def contract(name):
    path = Path(__file__).resolve().parents[1] / "schemas" / f"{name}-v1.schema.json"
    schema = json.loads(path.read_bytes())
    Draft202012Validator.check_schema(schema)
    return Draft202012Validator(schema)


def validate(validator, payload):
    error = next(validator.iter_errors(payload), None)
    if error:
        raise AssertionError(f"{error.json_path}: {error.message[:250]}")


def check(tool, root):
    api, replies = contract("api"), contract("query")
    model = json.loads((root / "json/api.json").read_bytes())
    validate(api, model)
    # Current writers emit even optional v1 fields. Readers must still accept historical snapshots.
    types = model["types"]
    assert all("enumUnderlyingType" in t for t in types)
    assert any(t["enumUnderlyingType"] for t in types if t["kind"] == "Enums")
    assert all("usesQualifiedNames" in m for t in types for m in t["members"])
    validate(api, {**model, "futureMetadata": {}, "state": "Partial", "types": []})
    assert not api.is_valid({**model, "schemaVersion": 2})
    assert not api.is_valid({**model, "types": None})
    symbol = model["types"][0]
    incomplete = dict(symbol)
    incomplete.pop("declaration")
    assert not api.is_valid({**model, "types": [incomplete]})
    assert not api.is_valid({**model, "types": [{**symbol, "members": [{"name": "missing"}]}]})

    def run(command, *args, code=0):
        p = subprocess.run([tool, command, *args, "--json"], capture_output=True, timeout=90)
        assert p.returncode == code, (command, p.returncode, p.stderr[:300])
        page = json.loads(p.stdout)
        validate(replies, page)
        assert page["command"] == command
        return page

    run("inspect", "CodeDocs.CSharp.sln", "--types-only", "--limit", "2")
    cases = run("search", root, "name:/^LoadAsync$/")
    item, = cases["results"]
    assert not replies.is_valid({**cases, "command": "show"})
    assert not replies.is_valid({**cases, "results": [{"id": item["id"]}]})
    assert run("search", root, "name:__NoSuchDeclaration__")["total"] == 0
    method = run("show", root, item["id"])
    assert method["detail"]["declaringType"]["id"] == item["typeId"]
    assert not replies.is_valid({**method, "detail": {**method["detail"], "declaringType": {}}})
    run("show", root, "CodeDocs.Model.SolutionDocument")
    run("uses", root, "CodeDocs.Model.SolutionDocument")
    run("coverage", root)
    report = run("coverage", root, "--missing")
    assert not replies.is_valid({**report, "detail": {**report["detail"], "missing": [{}]}})
    with tempfile.TemporaryDirectory() as folder:
        path = Path(folder) / "changed.json"
        symbol["accessibility"] = "internal" if symbol["accessibility"] == "public" else "public"
        model["state"] = "Partial"
        path.write_text(json.dumps(model), encoding="utf-8")
        diff = run("diff", root, path, code=2)
        assert diff["state"] == "Partial" and diff["results"][0]["change"] == "changed"
        delta, = diff["results"]
        assert delta["before"]["contract"]["accessibility"] != delta["after"]["contract"]["accessibility"]
        delta["after"]["contract"] = {"accessibility": 1}
        assert not replies.is_valid(diff)
    print("PASS: v1 snapshot, all CLI response shapes and negative validation cases.")


if __name__ == "__main__":
    path = Path(sys.argv[1]).resolve()
    check(path.with_suffix(".exe") if sys.platform == "win32" else path, Path(sys.argv[2]).resolve())
