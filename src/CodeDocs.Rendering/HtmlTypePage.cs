using System.Text;
using CodeDocs.Model;
using static CodeDocs.Rendering.HtmlMarkup;
using static CodeDocs.Rendering.DocumentationContent;

namespace CodeDocs.Rendering;

internal sealed class HtmlTypePage(ApiCatalog api, BuildOptions options)
{
    private string? Link(string id) => api.Links.Resolve(id, "../");
    private static string Token(string text) => text switch
    {
        "public" or "private" or "protected" or "internal" or "static" or "abstract" or "virtual" or "async" or
        "sealed" or "override" or "new" or "const" or "readonly" or "void" or "params" or "this" or "in" or "out"
        or "ref" or "string" or "object" or "int" or "byte" or "bool" or "float" or "double" or "long" or "decimal"
            => "<span class=\"kw\">" + E(text) + "</span>",
        _ => E(text)
    };
    private string Parts(IEnumerable<TextPart> parts) => string.Concat(parts.Select(p => p.TargetId is null
        ? Token(p.Text) : Linked(p.Text, Link(p.TargetId))));
    private string Declaration(SymbolDocument symbol) => "<pre class=\"declaration\"><code>" + Parts(symbol.Declaration) + "</code></pre>";

    public string Render(TypeDocument type)
    {
        var project = api.Projects[type.ProjectId];
        var b = new StringBuilder("<div class=\"crumb\">");
        b.Append(Linked(project.Name, "../" + HtmlPaths.Project(project)) + " / " +
            Linked(NamespaceName(type.Namespace), "../" + HtmlPaths.Namespace(type.Namespace) + "#p-" + StableId.Anchor(project.Id)));
        if (type.ContainingTypeId is { } owner && api.Types.TryGetValue(owner, out var parent))
            b.Append(" / " + Linked(parent.Name, Link(owner)));
        b.Append($"</div><h1 id=\"{type.Anchor}\" data-summary=\"{E(api.Entries[type.Id].Summary)}\"><span class=\"tag\">{E(SymbolKinds.Key(type))}</span> {E(type.Name)}</h1>");
        var bases = new Stack<string>();
        var visited = new HashSet<string> { type.Id };
        var current = type;
        while (current.BaseType is { } reference)
        {
            bases.Push(Linked(reference.Display, reference.TargetId is null ? null : Link(reference.TargetId)));
            if (reference.TargetId is not { } id || !visited.Add(id) || !api.Types.TryGetValue(id, out var next)) break;
            current = next;
        }
        if (bases.Count != 0)
            b.Append("<div class=\"inherit\">" + string.Join(" › ", bases) + " › <strong>" + E(type.Name) + "</strong></div>");
        b.Append(ObsoleteLabel(type) + Declaration(type));
        var docs = new HtmlDocumentationRenderer(Link);
        b.Append(docs.Render(type.Documentation));
        if (type.Interfaces.Count > 0)
            b.Append("<h2>Interfaces</h2>" + List(type.Interfaces.Select(i => Linked(i.Display, i.TargetId is null ? null : Link(i.TargetId)))));
        var uses = api.Uses[type.Id];
        foreach (var related in uses.Where(u => u.Kind is "BaseType" or "Interface").GroupBy(u => SymbolKinds.Of(u.Owner) == ApiKind.Interface
            ? "Derived Interfaces" : u.Kind == "BaseType" ? "Direct Subclasses" : "Implementing Types"))
            b.Append("<h2>" + related.Key + "</h2>" + List(related.Select(x => Linked(Qualified(x.Owner), Link(x.Owner.Id)))));
        if (options.Html.Pages.Contains("uses") && uses.Any())
        {
            var path = "../" + HtmlPaths.Uses(type);
            b.Append("<div class=\"uses\">" + Linked("Uses", path) + " · " +
                string.Join(" · ", uses.GroupBy(u => u.Kind).OrderBy(g => g.Key, StringComparer.Ordinal)
                    .Select(g => Linked(g.Key + " " + g.Count(), path + "#" + StableId.Anchor(g.Key)))) + "</div>");
        }
        b.Append(Generics(type.GenericParameters, Link));
        b.Append(Attributes(type.Attributes, Link));
        if (type.DelegateSignature is { } signature) b.Append(MemberMetadata(signature, Link));
        if (options.ShowDeclarationFiles) b.Append(Sources(type));
        if (api.Nested[type.Id].Any())
            b.Append("<h2>Nested Types</h2>" + List(api.Nested[type.Id].Select(t => Linked(t.Name, Link(t.Id)))));
        var groups = ApiCatalog.Groups(type).ToArray();
        if (groups.Length > 0)
        {
            b.Append("<div class=\"head\"><h2 id=\"summary\">Member Summary</h2>" + Filter("Filter members") + "</div>");
            b.Append("<div class=\"js controls-row\" id=\"criteria\"><div class=\"tabs\"></div><details><summary>Filters</summary><div class=\"facets\"></div></details></div>");
            b.Append("<table class=\"catalog members\"><thead><tr><th>Modifier and Type</th><th>Member</th><th>Description</th></tr></thead><tbody>");
            foreach (var member in groups.SelectMany(g => g)) b.Append(Row(member));
            b.Append("</tbody></table><p class=\"status\" role=\"status\"></p>");
        }
        foreach (var group in Presentation.Inherited(type))
            b.Append("<h3>" + E(group.Heading) + "</h3>" + List(group.Items.Select(m => Linked(m.Name, m.MemberId is null ? null : Link(m.MemberId)))));
        foreach (var group in groups)
        {
            b.Append("<section class=\"details\"><h2>" + E(group.Key) + " Details</h2>");
            foreach (var member in group)
            {
                var caption = api.Entries[member.Id].Name;
                if (member.GenericParameters.Count > 0)
                    caption += "<" + string.Join(", ", member.GenericParameters.Select(p => p.Name)) + ">";
                if (member.Parameters.Count != 0 || SymbolKinds.Of(member) is ApiKind.Method or ApiKind.Extension or ApiKind.Constructor)
                    caption += "(" + string.Join(", ", member.Parameters.Select(p => (p.RefKind switch
                    {
                        "None" => "", "RefReadOnlyParameter" => "ref readonly ", _ => p.RefKind.ToLowerInvariant() + " "
                    }) + p.Type.Display)) + ")";
                if (member.ExtensionReceiver is { } receiver) caption = receiver.Type.Display + "." + caption;
                if (member.UsesQualifiedNames || SymbolKinds.Of(member) is ApiKind.Operator or ApiKind.Conversion) caption = Presentation.Signature(member);
                b.Append($"<article id=\"{member.Anchor}\"><h3><a href=\"#{member.Anchor}\">{E(caption)}</a><a href=\"#summary\" class=\"up\">↑ Summary</a></h3>");
                b.Append(ObsoleteLabel(member) + Declaration(member));
                if (member.IsPrimaryConstructor) b.Append("<p>Primary constructor.</p>");
                b.Append(docs.Render(member.Documentation));
                b.Append(Generics(member.ExtensionTypeParameters, Link));
                b.Append(Generics(member.GenericParameters, Link));
                b.Append(MemberMetadata(member, Link));
                if (options.ShowDeclarationFiles) b.Append(Sources(member));
                b.Append("</article>");
            }
            b.Append("</section>");
        }
        return b.ToString();
    }

    private string Row(MemberDocument member)
    {
        var entry = api.Entries[member.Id];
        var parts = member.Declaration.ToList();
        var pivot = parts.FindIndex(p => p.TargetId == member.Id);
        if (pivot < 0) pivot = parts.FindIndex(p => p.Text == member.Name);
        var path = "#" + member.Anchor;
        var name = pivot < 0 ? Linked(entry.Signature, path)
            : Linked(parts[pivot].Text, path) + Parts(parts.Skip(pivot + 1));
        var files = options.ShowDeclarationFiles
            ? E(System.Text.Json.JsonSerializer.Serialize(member.Declarations.Select(s => s.File))) : "[]";
        return $"""
            <tr data-category="{E(SymbolKinds.Category(member))}" data-target="{member.Anchor}" data-access="{E(member.Accessibility)}"
              data-flags="{E(string.Join(" ", member.Modifiers))}" data-obsolete="{entry.Obsolete}" data-implicit="{entry.Implicit}" data-generated="{entry.Generated}" data-files="{files}">
              <td><code>{Parts(parts.Take(Math.Max(0, pivot)))}</code></td>
              <th scope="row"><code>{name}</code>{(entry.Implicit == true ? " <small>Implicit</small>" : "")}{(entry.Obsolete == true ? " <mark>Obsolete</mark>" : "")}</th>
              <td>{E(entry.Summary)}</td>
            </tr>
            """;
    }
    private static string Generics(IReadOnlyList<GenericParameterDocument> parameters, Func<string, string?> link)
    {
        if (parameters.Count == 0)
            return "";
        var b = new StringBuilder("<h3>Generic Parameters</h3>");
        foreach (var parameter in parameters)
        {
            var name = (parameter.Variance == "None" ? "" : parameter.Variance.ToLowerInvariant() + " ") + parameter.Name;
            b.Append("<h4><code>" + E(name) + "</code></h4>");
            b.Append(List(parameter.ConstraintDetails.Count > 0 ? parameter.ConstraintDetails.Select(c => string.Concat(c.Declaration.Select(p => Linked(p.Text, p.TargetId is null ? null : link(p.TargetId))))) : parameter.ConstraintItems.Select(c => E(c))));
            b.Append(Attributes(parameter.Attributes, link));
        }

        return b.ToString();
    }

    private static string MemberMetadata(MemberDocument member, Func<string, string?> link)
    {
        string Heading(string name) => "<h4>" + E(name) + "</h4>";
        var b = new StringBuilder(Attributes(member.Attributes, link));
        foreach (var group in Presentation.AttributeGroups(member))
            b.Append(Heading(group.Heading) + Attributes(group.Attributes, link, false));
        return b.ToString();
    }

    internal static string Attributes(IReadOnlyList<AttributeDocument> attributes, Func<string, string?> link, bool heading = true)
    {
        if (attributes.Count == 0)
            return "";
        var title = heading ? "<h3>Attributes</h3>" : "";
        return title + List(attributes.Select(a => (a.Target is "return" or "module" or "field" ? a.Target + ": " : "") + Linked(a.Display, a.Type?.TargetId is { } id ? link(id) : null)));
    }

    private static string Sources(SymbolDocument symbol)
    {
        if (symbol.Declarations.Count == 0)
            return "";
        return ("<details><summary>Declared in</summary>") + List(symbol.Declarations.Select(s => ("<code>" + E(s.File) + ":" + s.Line + "</code>") + (s.Generated ? " (generated)" : ""))) + ("</details>");
    }
}
