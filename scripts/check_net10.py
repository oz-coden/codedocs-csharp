"""Check the packaged CLI against a standalone C# 14 project."""
import json
import subprocess
import sys
import tempfile
from pathlib import Path


def main():
    tool = Path(sys.argv[1]).resolve()
    with tempfile.TemporaryDirectory(prefix="codedocs sample ") as folder:
        root = Path(folder)
        project = root / "Catalog.csproj"
        project.write_text("""<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <LangVersion>14.0</LangVersion>
  </PropertyGroup>
</Project>""", encoding="utf-8")
        (root / "Catalog.cs").write_text("""
namespace Catalog;
/// <summary>Range <c>[left, right)</c> &amp; "bounds".</summary>
public sealed class Book
{
    /// <summary>Display label for the catalog.</summary>
    public string Title { get; set => field = value.Trim(); } = "";
    public int Find(int index) => index;
    public string Find(string name) => name;
    public T Echo<T>(string name, T value) => value;
    public Other Related => new();
    public string Alias => HiddenValue();
    public readonly string Field = HiddenValue();
    public const int Limit = 7;
    [System.Obsolete("Use Title instead", true)]
    public void Legacy() { }
    private static string HiddenValue() => "implementation";
    private void HiddenOperation() { }
}
public partial class Other
{
    public partial int Count { get; }
    public partial event System.Action Changed;
}
public partial class Other
{
    public partial int Count => 42;
    public partial event System.Action Changed { add { } remove { } }
}
""", encoding="utf-8")
        (root / "A.cs").write_text("""
namespace East { public class Token {} }
namespace West { public class Token {} }
namespace Catalog {
    /// <summary>   </summary>
    public partial class Gateway {
        public void Take(East.Token token) {}
        public void Take(West.Token token) {}
    }
}
""", encoding="utf-8")
        (root / "B.cs").write_text("""
namespace Catalog;
/// <summary>Accepts tokens from either side.</summary>
public partial class Gateway {}
""", encoding="utf-8")
        (root / "intro.md").write_text("# Catalog guide\nRead {@link Book}. <script>bad()</script>", encoding="utf-8")
        (root / "codedocs.json").write_text(json.dumps({
            "documentation": {"overview": "intro.md"},
            "html": {"density": "compact", "theme": "dark", "sidebarWidth": 300}
        }), encoding="utf-8")
        subprocess.run(["dotnet", "build", str(project), "-c", "Release"], check=True)
        subprocess.run([str(tool), "build", str(project), "--format", "markdown",
                        "--format", "html", "--format", "json", "--single-file", "-o", str(root / "docs")], check=True, cwd=root)
        html = root / "docs/html"
        home = (html / "index.html").read_text(encoding="utf-8")
        assert 'data-density="compact"' in home and 'data-theme="dark"' in home
        assert 'Catalog guide' in home and 'Book</a>' in home and '<script>bad()' not in home
        assert 'href="alphabetical.html"' in home
        alphabet = (html / "alphabetical.html").read_text(encoding="utf-8")
        assert "<h1>Index</h1>" in alphabet and "Echo" in alphabet
        assert (html / "constants.html").exists() and (html / "obsolete.html").exists()
        assert not (html / "extensions.html").exists()
        result = (root / "docs" / "markdown" / "api.md").read_text(encoding="utf-8")
        for expected in ("Book", "Title", "Display label for the catalog", "Take(East.Token token)", "Take(West.Token token)"):
            if expected not in result:
                raise RuntimeError(f"Missing public documentation: {expected}")
        def inspect(*args, expected=0):
            run = subprocess.run([str(tool), "inspect", *args], cwd=root, capture_output=True, text=True)
            assert run.returncode == expected, run.stderr
            assert "Projects:" not in run.stdout
            return run.stdout

        def snapshot():
            return {p: p.read_bytes() for p in (root / "docs").rglob("*") if p.is_file()}

        before = snapshot()
        export = json.loads((root / "docs/json/api.json").read_bytes())
        assert export["schemaVersion"] == 1
        other = next(t for t in export["types"] if t["name"] == "Other")
        for name in ("Count", "Changed"):
            member, = [m for m in other["members"] if m["name"] == name]
            assert len(member["declarations"]) == 2, member
            assert all(set(s) == {"file", "line", "generated"} for s in member["declarations"])
        listing = inspect("--types-only")
        assert "Book" in listing and "Other" in listing and "Title" not in listing
        detail = inspect("--namespace", "Catalog", "--project", "Catalog", "--type", "Catalog.Book")
        assert "Title" in detail and "Display label" in detail and "Catalog.Other" not in detail and "Changed" not in detail, detail
        assert "Limit" in detail and "7" in detail
        matches = inspect("--member", "Find")
        assert matches.count('Range [left, right) & "bounds".') == 1, matches
        assert matches.count("Find(") == 2 and "Title" not in matches and "Other" not in matches, matches
        assert not inspect("--type", "Absent", expected=3)
        assert not inspect("-o", "docs", expected=3)
        for flag, value in (("--limit", "0"), ("--offset", "-1"), ("--query", " "), ("--id", "")):
            assert not inspect(flag, value, expected=3)
        def page(*args, expected=0):
            data = json.loads(inspect("--json", *args, expected=expected))
            assert data["schemaVersion"] == 1 and data["state"] == "Success"
            return data

        first = page("--query", "fInD", "--limit", "1")
        second = page("--query", "find", "--limit", "1", "--offset", "1")
        assert first["total"] == second["total"] == 2 and second["offset"] == 1
        a, = first["results"]
        b, = second["results"]
        assert a["declaringTypeSummary"] == 'Range [left, right) & "bounds".' and a["summary"] == ""
        assert a["id"] != b["id"] and a["typeId"] == b["typeId"]
        assert page("--id", a["id"])["results"] == [a]
        assert page("--query", "display LABEL", "--type", "Book")["results"][0]["name"] == "Title"
        assert page("--query", "HiddenValue", expected=3)["total"] == 0
        assert page("--offset", "9999")["results"] == []
        tokens = page("--member", "Take")["results"]
        assert {t["signature"] for t in tokens} == {"public void Take(East.Token token)", "public void Take(West.Token token)"}
        assert all(t["declaringTypeSummary"] == "Accepts tokens from either side." for t in tokens)
        related, = page("--member", "Related")["results"]
        assert other["id"] in related["references"], related
        assert page("--id", other["id"])["results"][0]["type"] == "Catalog.Other"
        cases = json.loads(Path(__file__).with_name("search_cases.json").read_text(encoding="utf-8"))
        for q, names in cases:
            result = page("--query", q)
            assert [r["name"] for r in result["results"]] == names, (q, result)
        for invalid in ("unknown:field", "name:/[/", "name:/find/g", "documented:maybe", "(Find OR", "NOT"):
            assert not inspect("--query", invalid, expected=3)
        from check_snapshot_queries import check as check_queries
        check_queries(tool, root, cases)
        if "--browser" in sys.argv:
            from check_html import check
            check(html, cases)
        assert before == snapshot()
        for hidden in ("HiddenOperation", "HiddenValue", "value.Trim"):
            assert hidden not in detail and all(hidden.encode() not in data for data in before.values()), hidden


if __name__ == "__main__":
    main()
