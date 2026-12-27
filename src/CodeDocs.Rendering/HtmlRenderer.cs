using System.Net;
using CodeDocs.Model;
using static CodeDocs.Rendering.DocumentationContent;
using static CodeDocs.Rendering.HtmlMarkup;

namespace CodeDocs.Rendering;

/// <summary>Renders a static HTML reference with local assets from the semantic model.</summary>
public static class HtmlRenderer
{
    /// <summary>Writes index.html and supporting files to a fresh directory. The caller handles replacement and incomplete analysis.</summary>
    public static void Render(SolutionDocument doc, BuildOptions options, string directory)
    {
        var api = new ApiCatalog(doc);
        var notes = new HtmlNotes(api, options.Notes);
        var indexes = new HtmlIndexes(api, options).Build();
        var layout = new HtmlLayout(doc, options, directory, indexes.ToDictionary(x => x.Key, x => x.Value.Title));
        foreach (var (key, page) in indexes)
            layout.Page(key + ".html", page.Title, "<h1>" + E(page.Title) + "</h1>" + page.Body);

        var rootProject = doc.Projects.FirstOrDefault(p => p.File == doc.Input);
        var overview = options.Notes.Overview != null ? notes.Markdown(options.Notes.Overview, "")
            : rootProject != null ? notes.Project(rootProject, "") : "";
        var version = rootProject?.AssemblyVersion is { } v ? "v" + E(v) + " · " : "";
        static string TypeCount(int count) =>
            count + "<span class=\"count-unit\" aria-hidden=\"true\">" + (count == 1 ? " type" : " types") + "</span>";
        var projects = doc.Projects.Select(p => Row(Linked(p.Name, HtmlPaths.Project(p)), E(notes.Description(p)), TypeCount(p.TypeIds.Count)));
        var namespaces = doc.Namespaces.Select(n => Row(Linked(NamespaceName(n.Name), HtmlPaths.Namespace(n.Name)),
            E(notes.NamespaceSummary(n.Name)), TypeCount(n.TypeIds.Count)));
        layout.Page("index.html", doc.Name, $"<h1>{E(doc.Name)} API</h1><p class=\"muted\">{version}{doc.Projects.Count} projects · {doc.Types.Count} types · {api.Symbols.Length - doc.Types.Count} members</p>" +
            overview + "<h2 id=\"projects\">Projects</h2>" + Table(["Project","Description","Types"], projects) +
            "<h2 id=\"namespaces\">Namespaces</h2>" + Table(["Namespace","Description","Types"], namespaces));
        if (doc.Types.Count != 0) layout.Page("types.html","Types","<h1>Types</h1>" + Types(api, doc.Types, ""));
        else layout.Page("types.html","Types","<h1>Types</h1><p>No visible types.</p>");

        foreach (var p in doc.Projects)
        {
            var types = api.ByProject[p.Id];
            var content = $"<h1>{E(p.Name)}</h1>{notes.Project(p,"../")}<h2>Information</h2><p><code>{E(p.File)}</code> · {E(p.AssemblyName)} {E(p.AssemblyVersion ?? "")} · {E(p.TargetFramework ?? "")} · C# {E(p.LanguageVersion)} · Nullable: {E(p.NullableContext)}</p>";
            var refs = p.ReferencedProjectIds.Where(api.Projects.ContainsKey).Select(id => api.Projects[id]).ToArray();
            if (refs.Length > 0)
                content += "<h2>Project References</h2>" + List(refs.Select(r => Linked(r.Name, "../" + HtmlPaths.Project(r))));
            if (types.Any())
                content += "<h2>Namespaces</h2>" + List(types.Select(t => t.Namespace).Distinct().Order(StringComparer.Ordinal)
                    .Select(ns => Linked(NamespaceName(ns), "../" + HtmlPaths.Namespace(ns) + "#p-" + StableId.Anchor(p.Id)))) +
                    "<h2>Types</h2>" + Types(api, types, "../");
            layout.Page(HtmlPaths.Project(p), p.Name, content + HtmlTypePage.Attributes(p.Attributes, id => api.Links.Resolve(id,"../")));
        }

        static string? Parent(string ns) => ns.LastIndexOf('.') is var i && i >= 0 ? ns[..i] : null;
        var children = doc.Namespaces.ToLookup(n => Parent(n.Name), n => n.Name);
        foreach (var ns in doc.Namespaces)
        {
            var types = api.ByNamespace[ns.Name];
            var title = NamespaceName(ns.Name);
            var content = "<h1>" + E(title) + "</h1>" + notes.Namespace(ns.Name);
            var owners = types.Select(t => t.ProjectId).Distinct().Select(id => api.Projects[id]);
            content += "<h2>Projects</h2>" + List(owners.Select(p =>
                $"<span id=\"p-{StableId.Anchor(p.Id)}\">{Linked(p.Name,"../" + HtmlPaths.Project(p))}</span>"));
            var related = children[ns.Name].AsEnumerable();
            if (Parent(ns.Name) is { } parent && api.ByNamespace.Contains(parent)) related = related.Prepend(parent);
            if (related.Any())
                content += "<h2>Related Namespaces</h2>" + List(related.Select(n => Linked(n, "../" + HtmlPaths.Namespace(n))));
            layout.Page(HtmlPaths.Namespace(ns.Name), title, content + "<h2>Types</h2>" + Types(api, types, "../"));
        }
        var typePage = new HtmlTypePage(api, options);
        foreach (var type in doc.Types)
        {
            layout.Page("types/" + type.Anchor + ".html", type.Name, typePage.Render(type));
            if (options.Html.Pages.Contains("uses") && api.Uses[type.Id].Any())
                layout.Page(HtmlPaths.Uses(type), "Uses of " + type.Name, HtmlIndexes.Uses(api, type));
        }
        if (options.Search)
            layout.Page("search.html","Search","""
                <h1>Search</h1><noscript>Enable JavaScript for search. Browse Types without JavaScript.</noscript>
                <div id="scope" class="js facets"></div><p role="status" id="result-count"></p>
                <div id="matches"></div><div class="js pager"><button id="prev">Previous</button><button id="next">Next</button></div>
                """);
        HtmlAssets.WriteAll(api, options, directory);
    }

    private static string Types(ApiCatalog api, IEnumerable<TypeDocument> types, string prefix)
    {
        var rows = Presentation.OrderTypes(types).Select(t =>
        {
            var p = api.Projects[t.ProjectId];
            return $"<tr data-category=\"{E(t.Kind)}\" data-project=\"{StableId.Anchor(p.Id)}\" data-label=\"{E(p.Name)}\">" +
                "<th scope=\"row\">" + Linked(t.Name,api.Links.Resolve(t.Id,prefix)) + "<small>" + E(NamespaceName(t.Namespace)) + "</small></th>" +
                "<td>" + Linked(p.Name,prefix + HtmlPaths.Project(p)) + "</td><td>" + E(api.Entries[t.Id].Summary) + "</td></tr>";
        });
        return "<div class=\"head\">" + Filter("Filter types") + "<div class=\"js facets\"></div></div><div class=\"tabs js\"></div>" +
            Table(["Type","Project","Description"], rows) + "<p role=\"status\" class=\"status\"></p>";
    }
}

internal static class HtmlMarkup
{
    internal static string E(string text) => WebUtility.HtmlEncode(text);
    internal static string Linked(string label, string? url) => url == null ? E(label) : $"<a href=\"{E(url)}\">{E(label)}</a>";
    internal static string Qualified(TypeDocument type) => type.Namespace.Length == 0 ? type.Name : type.Namespace + "." + type.Name;
    internal static string List(IEnumerable<string> items) => "<ul>" + string.Concat(items.Select(i => "<li>" + i + "</li>")) + "</ul>";
    internal static string Row(params string[] cells) => "<tr><td>" + string.Join("</td><td>", cells) + "</td></tr>";
    internal static string Table(string[] headings, IEnumerable<string> rows) =>
        "<table class=\"catalog\"><thead><tr><th>" + string.Join("</th><th>", headings) + "</th></tr></thead><tbody>" + string.Concat(rows) + "</tbody></table>";
    internal static string Filter(string label) => $"<label class=\"filter js\"><input type=\"search\" id=\"filter\" placeholder=\"{label}\" aria-label=\"{label}\"></label>";
    internal static string ObsoleteLabel(SymbolDocument s)
    {
        if (SymbolKinds.Obsolete(s) is not { } a) return "";
        var message = a.ConstructorValues.FirstOrDefault()?.Value as string;
        return "<span class=\"warning\">Obsolete · " + (a.ConstructorValues.ElementAtOrDefault(1)?.Value is true ? "Error" : "Warning") +
            (message == null ? "" : " · " + E(message)) + "</span>";
    }
}
