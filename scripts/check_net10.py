"""Check the packaged CLI against a standalone C# 14 project."""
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
public sealed class Book
{
    /// <summary>Display label for the catalog.</summary>
    public string Title { get; set => field = value.Trim(); } = "";
    private void HiddenOperation() { }
}
""", encoding="utf-8")
        subprocess.run(["dotnet", "build", str(project), "-c", "Release"], check=True)
        subprocess.run([str(tool), "build", str(project), "--format", "markdown",
                        "--single-file", "-o", str(root / "docs")], check=True)
        result = (root / "docs" / "api.md").read_text(encoding="utf-8")
        for expected in ("Book", "Title", "Display label for the catalog"):
            if expected not in result:
                raise RuntimeError(f"Missing public documentation: {expected}")
        for hidden in ("HiddenOperation", "value.Trim"):
            if hidden in result:
                raise RuntimeError(f"Unexpected implementation detail: {hidden}")


if __name__ == "__main__":
    main()
