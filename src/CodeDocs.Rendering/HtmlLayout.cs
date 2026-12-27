using CodeDocs.Model;
using static CodeDocs.Rendering.HtmlMarkup;
using static CodeDocs.Rendering.RenderOutput;

namespace CodeDocs.Rendering;

internal static class HtmlPaths
{
    internal static string Namespace(string ns) => "namespaces/" + StableId.Anchor("N:" + ns) + ".html";
    internal static string Project(ProjectDocument p) => "projects/" + StableId.Anchor(p.Id) + ".html";
    internal static string Uses(TypeDocument t) => "uses/" + t.Anchor + ".html";
}

internal sealed class HtmlLayout(SolutionDocument doc, BuildOptions options, string directory, IReadOnlyDictionary<string,string> pages)
{
    public void Page(string file, string title, string content)
    {
        var root = file.Contains('/') ? "../" : "";
        var prefs = options.Html;
        string Nav(string label, string href) => Linked(label, root + href);
        string Script(string asset) => $"<script defer src=\"{root}assets/{asset}.js\"></script>";
        var primary = Nav("Overview","index.html") + Nav("Projects","index.html#projects") + Nav("Namespaces","index.html#namespaces")
            + Nav("Types","types.html") + (pages.ContainsKey("tree") ? Nav("Tree","tree.html") : "");
        var optional = string.Concat(pages.Where(p => p.Key != "tree").Select(p => Nav(p.Value, p.Key + ".html")));
        var warning = doc.State == AnalysisState.Partial
            ? "<div class=\"warning\" role=\"alert\">Warning: generated from an incomplete compilation. Some API information may be missing or unresolved.</div>" : "";
        var search = options.Search ? $"""
            <form role="search" class="global js" action="{root}search.html">
              <input type="search" name="q" id="search" aria-label="Search API" placeholder="Search API   /" autocomplete="off" aria-controls="suggestions">
              <div id="suggestions" hidden></div>
              <span role="status" class="sr-only" id="search-status"></span>
            </form>
            """ : "";
        var preview = prefs.Preview ? """<label><input type="checkbox" id="previews" checked> Link previews</label>""" : "";
        var html = $"""
            <!doctype html>
            <html lang="en" data-root="{root}" data-key="{StableId.Anchor(doc.Input)}" data-theme="{E(prefs.Theme)}" data-density="{E(prefs.Density)}" data-width="{prefs.SidebarWidth}" data-wrap="{(prefs.Wrap ? "yes" : "no")}">
            <head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <title>{E(title)} — {E(doc.Name)} · CodeDocs</title>
            <link rel="stylesheet" href="{root}assets/site.css">
            {Script("site")}{(options.Search ? Script("search") : "")}{(prefs.Preview ? Script("preview") : "")}</head>
            <body><a class="skip" href="#content">Skip to content</a>
            <header>
              <button class="sidebtn js" aria-label="Toggle sidebar" aria-controls="sidebar" aria-expanded="true">
                <svg viewBox="0 0 24 24" aria-hidden="true"><rect x="3" y="4" width="18" height="16" rx="2"/><path d="M10 4v16M6 9h1m-1 3h1"/></svg>
              </button>
              <a class="brand" href="{root}index.html" aria-label="{E(doc.Name)} overview"><b><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M3 5q5-2 9 1 4-3 9-1v15q-5-2-9 1-4-3-9-1zM12 6v15M6 9h3M6 13h3M15 9h3M15 13h3"/></svg></b>CodeDocs</a>
              <div class="product" title="{E(doc.Name)}">{E(doc.Name)}</div>
              <nav aria-label="Main" class="mainnav">
                <div>{primary}</div>
                <details><summary>More</summary><div class="popup">{primary}{optional}</div></details>
              </nav>
              {search}
              <div class="controls js">
                <div class="density" role="group" aria-label="Density"><button data-d="compact">Compact</button><button data-d="standard">Standard</button><button data-d="comfortable">Comfortable</button></div>
                <details class="settings"><summary aria-label="Reading settings" title="Reading settings"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M3 7h3m6 0h9M3 17h9m6 0h3"/><circle cx="9" cy="7" r="3"/><circle cx="15" cy="17" r="3"/></svg></summary>
                  <div class="popup">
                    <label>Density<select id="density"><option value="compact">Compact</option><option value="standard">Standard</option><option value="comfortable">Comfortable</option></select></label>
                    <label>Theme<select id="theme"><option value="system">System</option><option value="light">Light</option><option value="dark">Dark</option></select></label>
                    <label>Sidebar width<input type="range" id="width" min="200" max="480" step="1"></label>
                    <label><input type="checkbox" id="wrap"> Wrap code</label>{preview}
                    <button id="reset">Restore defaults</button>
                  </div>
                </details>
              </div>
            </header>
            <div class="layout"><div class="shade" hidden></div>
              <aside id="sidebar" class="js" aria-label="Sidebar">
                <div class="navtop"><div class="switch"><button aria-pressed="true">Contents</button><button aria-pressed="false">Explorer</button></div>
                  <label class="filter"><input type="search" placeholder="Filter contents   ." aria-label="Filter sidebar"></label>
                </div>
                <nav aria-label="Contents" id="contents"></nav><nav id="explorer" aria-label="Explorer" hidden></nav>
              </aside>
              <main id="content">{warning}{content}<footer>{E(doc.Name)} · Generated by CodeDocs.CSharp {E(doc.ToolVersion)}</footer></main>
            </div><div class="toast" role="status" hidden></div></body></html>
            """;
        Write(directory, file, html);
    }
}
