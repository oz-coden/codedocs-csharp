using System.Text.Json;
using System.Text.Json.Serialization;
using CodeDocs.Model;
using static CodeDocs.Rendering.RenderOutput;
using static CodeDocs.Rendering.DocumentationContent;

namespace CodeDocs.Rendering;

internal static class HtmlAssets
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
    private static string Resource(string name)
    {
        using var stream = typeof(HtmlAssets).Assembly.GetManifestResourceStream("Web." + name)
            ?? throw new InvalidOperationException("Missing embedded asset " + name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
    public static void WriteAll(ApiCatalog api, BuildOptions options, string directory)
    {
        void Asset(string file, string contents) => Write(directory, "assets/" + file, contents);
        Asset("site.css", Resource("site.css"));
        Asset("site.js", string.Join("\n", new[] { "site.js", "reading.js", "navigation.js", "filters.js", "copy.js" }.Select(Resource)));
        Asset("explorer.js", "window.CodeDocsTree=" + JsonSerializer.Serialize(api.Doc.Projects.Select(p => new
        {
            name = p.Name, path = p.File, url = HtmlPaths.Project(p),
            groups = api.ByProject[p.Id].GroupBy(t => t.Namespace).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new
            {
                name = NamespaceName(g.Key), url = HtmlPaths.Namespace(g.Key) + "#p-" + StableId.Anchor(p.Id),
                items = Presentation.OrderTypes(g).Select(t => new { name = t.Name, url = api.Links[t.Id] })
            })
        }), Options) + ";");

        if (options.Html.Preview)
        {
            Asset("preview.js", Resource("preview.js"));
            var byType = api.Doc.Types.ToDictionary(t => t.Id, t => new
            {
                members = t.Members.Count,
                uses = options.Html.Pages.Contains("uses") ? api.Uses[t.Id].Select(u => u.Symbol.Id).Distinct().Count() : 0
            });
            var cards = api.Symbols.Select(x =>
            {
                var entry = api.Entries[x.Symbol.Id];
                return new
                {
                    id = x.Symbol.Anchor, entry.Signature, entry.Summary, entry.Kind, entry.Scope, entry.Url,
                    counts = byType.GetValueOrDefault(x.Symbol.Id)
                };
            });
            Asset("previews.js", "window.CodeDocsCards=" + JsonSerializer.Serialize(cards, Options) + ";");
        }
        if (!options.Search) return;
        if (options.Html.Snapshot && !options.Formats.Contains("json")) SnapshotStore.Save(directory, api.Doc);
        var projects = api.Doc.Projects.Select(p => new HtmlEntry(new(p.Name, p.File, "", "Project", p.Name, ""), HtmlPaths.Project(p)));
        var namespaces = api.Doc.Namespaces.Select(n => new HtmlEntry(new(NamespaceName(n.Name), "", "",
            "Namespace", "", n.Name), HtmlPaths.Namespace(n.Name)));
        var json = JsonSerializer.Serialize(projects.Concat(namespaces).Concat(api.Entries.Values), Options);
        Write(directory, "search-index.json", json);
        Asset("search-index.js", "window.CODEDOCS_SEARCH=" + json + ";");
        Asset("search.js", Resource("query.js") + "\n" + Resource("search.js"));
    }
}
