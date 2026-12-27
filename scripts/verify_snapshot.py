"""Validate real CLI snapshots without depending on compiler or renderer internals."""

import hashlib
import json
import xml.etree.ElementTree as ET
import re
import sys
import subprocess
from html.parser import HTMLParser
from pathlib import Path
from urllib.parse import unquote, urlsplit


class Page(HTMLParser):
    def __init__(self, text):
        super().__init__(convert_charrefs=True)
        self.ids = set()
        self.links = []
        self.text = []
        self.feed(text)

    def handle_starttag(self, tag, attrs):
        attrs = dict(attrs)
        if "id" in attrs:
            assert attrs["id"] not in self.ids, f"Duplicate HTML id: {attrs['id']}"
            self.ids.add(attrs["id"])
        key = {"a": "href", "link": "href", "script": "src", "form": "action"}.get(tag)
        if key in attrs:
            self.links.append(attrs[key])

    def handle_data(self, data):
        self.text.append(data)


def check_public_site(site, model, search):
    """Check the actual web payload, including the three lazy-loaded indexes."""
    def index(file, variable):
        js = (site / "assets" / file).read_text(encoding="utf-8").strip()
        prefix = f"window.{variable}="
        assert js.startswith(prefix) and js.endswith(";"), file
        return json.loads(js[len(prefix):-1])

    def anchor(symbol_id):
        return "s-" + hashlib.sha256(symbol_id.encode()).hexdigest()

    projects = {f"projects/{anchor(p['id'])}.html" for p in model["projects"]}
    namespaces = {f"namespaces/{anchor('N:' + n['name'])}.html" for n in model["namespaces"]}
    type_pages = {f"types/{t['anchor']}.html" for t in model["types"]}
    symbols = {f"types/{t['anchor']}.html#{s['anchor']}" for t in model["types"] for s in [t, *t["members"]]}
    assert {entry["url"] for entry in search} == projects | namespaces | symbols, "Search differs from public API"
    assert index("search-index.js", "CODEDOCS_SEARCH") == search, "Browser and JSON indexes differ"
    cards = index("previews.js", "CodeDocsCards")
    assert len(cards) == len(symbols) and {c["url"] for c in cards} == symbols, "Preview index differs from public API"
    assert all(c["url"].endswith("#" + c["id"]) for c in cards)
    tree = index("explorer.js", "CodeDocsTree")
    assert {p["url"] for p in tree} == projects
    groups = [g for p in tree for g in p["groups"]]
    assert {g["url"].split("#")[0] for g in groups} == namespaces
    assert {i["url"] for g in groups for i in g["items"]} == {
        f"types/{t['anchor']}.html#{t['anchor']}" for t in model["types"]}

    required = projects | namespaces | type_pages | {
        "index.html", "types.html", "search.html", "search-index.json", "help.html", "tree.html", "alphabetical.html",
        "assets/site.css", "assets/site.js", "assets/search.js", "assets/search-index.js",
        "assets/preview.js", "assets/previews.js", "assets/explorer.js",
    }
    optional = {"attributes.html", "constants.html", "extensions.html", "obsolete.html"}
    optional.update(f"uses/{t['anchor']}.html" for t in model["types"])
    files = set()
    for path in site.rglob("*"):
        assert not path.is_symlink(), f"Link in public site: {path}"
        if not path.is_dir():
            assert path.is_file() and path.stat().st_nlink == 1, f"Unexpected file: {path}"
            files.add(path.relative_to(site).as_posix())
    assert required <= files, f"Missing public files: {required - files}"
    assert files <= required | optional, f"Unexpected public files: {files - required - optional}"
    print(f"Public site: {len(files)} files, {len(symbols)} public symbol URLs verified.")


def missing_summaries(symbols, search):
    """Check the summaries readers actually see, including merged partial declarations."""
    entries = {urlsplit(e["url"]).fragment: e for e in search if "#" in e["url"]}
    missing = []
    for symbol in symbols:
        entry = entries[symbol["anchor"]]
        assert entry["implicit"] == symbol["isImplicitlyDeclared"], symbol["id"]
        if entry["implicit"]:
            continue
        documented = bool(entry["summary"].strip())
        assert entry["documented"] == documented, symbol["id"]
        if documented:
            xml = symbol["documentation"]["xml"]
            assert xml and ET.fromstring(xml).findall("summary"), symbol["id"]
        else:
            missing.append(symbol["id"])
    return missing


def validate(root, visibility):
    model = json.loads((root / "json/api.json").read_text(encoding="utf-8"))
    assert model["state"] == "Success", model["state"]
    assert model["visibility"] == visibility, f"{root} must have visibility {visibility}"
    assert len(model["projects"]) == 5, "Expected all solution projects"
    types = model["types"]
    assert types, "No types exported"
    expected = {"SolutionDocument", "WorkspaceLoader", "SiteRenderer", "BuildOptions"}
    assert expected <= {t["name"] for t in types}, "Expected public types missing"
    symbols = [s for t in types for s in [t, *t["members"]]]
    ids = [s["id"] for s in symbols]
    anchors = [s["anchor"] for s in symbols]
    assert len(ids) == len(set(ids)), "Symbol IDs collided"
    assert len(anchors) == len(set(anchors)), "Symbol anchors collided"
    pages = {p.resolve(): Page(p.read_text(encoding="utf-8")) for p in (root / "html").rglob("*.html")}
    site = (root / "html").resolve()
    links = 0
    for path, page in pages.items():
        for url in page.links:
            parsed = urlsplit(url)
            if parsed.scheme or parsed.netloc:
                continue
            target = (path.parent / unquote(parsed.path)).resolve() if parsed.path else path
            assert target.is_relative_to(site), f"Target outside the site: {url} from {path}"
            assert target.is_file(), f"Missing target {url} from {path}"
            if parsed.fragment and target in pages:
                assert parsed.fragment in pages[target].ids, f"Missing anchor {url} from {path}"
            links += 1
    assert len(list((root / "html/types").glob("*.html"))) == len(types), "Type page count mismatch"
    for t in types:
        path = (root / "html/types" / (t["anchor"] + ".html")).resolve()
        assert t["anchor"] in pages[path].ids, f"Missing type anchor for {t['name']}"
        for member in t["members"]:
            assert member["anchor"] in pages[path].ids, f"Missing member detail {member['id']}"
    search = json.loads((root / "html/search-index.json").read_text(encoding="utf-8"))
    expected_entries = len(model["projects"]) + len(model["namespaces"]) + len(symbols)
    assert len(search) == expected_entries, "Search index missing symbols"
    for entry in search:
        parsed = urlsplit(entry["url"])
        target = (root / "html" / parsed.path).resolve()
        assert target in pages and (not parsed.fragment or parsed.fragment in pages[target].ids), entry
    markdown_files = list((root / "markdown").rglob("*.md"))
    for path in markdown_files:
        content = path.read_text(encoding="utf-8")
        # Check the generator's explicit symbol links, excluding documentation/code text.
        for target_file, anchor in re.findall(r"\]\(([^)\n]*?)#(s-[0-9a-f]{64})\)", content):
            target = (path.parent / target_file).resolve() if target_file else path
            assert target.is_file(), f"Missing Markdown target {target}"
            assert f'id="{anchor}"' in target.read_text(encoding="utf-8"), f"Missing Markdown anchor {anchor}"
    single = root / "markdown/api.md"
    if single.exists():
        text = single.read_text(encoding="utf-8")
        for anchor in anchors:
            assert f'id="{anchor}"' in text, f"Missing single-file symbol {anchor}"
    else:
        assert (root / "markdown/README.md").is_file()
        assert len(list((root / "markdown/types").glob("*.md"))) == len(types)
    if visibility == "Public":
        check_public_site(site, model, search)
        missing = missing_summaries(symbols, search)
        assert not missing, f"{len(missing)} undocumented declarations: {missing[:8]}"
    result = {
        "documented_types": sum(bool(t["documentation"]["xml"]) for t in types),
        "documented_members": sum(bool(m["documentation"]["xml"]) for t in types for m in t["members"]),
        "projects": len(model["projects"]), "namespaces": len(model["namespaces"]),
        "types": len(types), "members": len(symbols) - len(types), "html_pages": len(pages),
        "html_links_checked": links, "search_entries": len(search),
        "markdown_files": len(markdown_files),
        "markdown_bytes": sum(p.stat().st_size for p in markdown_files),
    }
    print(root.name + ": " + json.dumps(result, sort_keys=True))
    return result


def hashes(root):
    return {p.relative_to(root).as_posix(): hashlib.sha256(p.read_bytes()).hexdigest()
            for p in root.rglob("*") if p.is_file()}


def main():
    first, repeated, public = map(Path, sys.argv[1:4])
    if len(sys.argv) > 4:
        tool = Path(sys.argv[4]).resolve()
        if sys.platform == "win32":
            tool = tool.with_suffix(".exe")

        def read(command, *args):
            proc = subprocess.run([str(tool), command, str(public), *args, "--json"], check=True, capture_output=True)
            return json.loads(proc.stdout)

        result = read("search", "kind:method name:/^LoadAsync$/ param:CodeDocs.Model.Visibility")
        loader, = result["results"]
        detail = read("show", loader["id"])["detail"]
        assert "SolutionDocument" in detail["returns"] and detail["references"]
        model = read("show", "CodeDocs.Model.SolutionDocument")["detail"]["symbol"]
        assert model["id"] in detail["references"]
        uses = read("uses", model["id"], "--limit", "500")
        assert any(m["symbol"]["id"] == loader["id"] for m in uses["results"])
        render = read("show", "CodeDocs.Cli.OutputTransaction.Render")["detail"]
        assert "OnIncomplete" in render["symbol"]["summary"]
        assert "standard" in read("show", "CodeDocs.Model.HtmlPreferences.Density")["detail"]["symbol"]["summary"]
        print("PASS: offline public API search, decision points and round-trip references.")
    all_result = validate(first, "All")
    public_result = validate(public, "Public")
    assert all_result["types"] > public_result["types"], "Visibility did not filter private/internal types"
    assert all_result["members"] > public_result["members"], "Visibility did not filter members"
    a, b = hashes(first), hashes(repeated)
    assert a == b, "Repeated generation changed output: " + str(sorted(k for k in a.keys() | b.keys() if a.get(k) != b.get(k)))
    print(f"Determinism: {len(a)} files are byte-identical across two independent generations.")
    print("PASS: real solution snapshots, internal links, search coverage, visibility and determinism.")


if __name__ == "__main__":
    main()
