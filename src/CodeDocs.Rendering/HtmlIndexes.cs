using System.Globalization;
using System.Text;
using CodeDocs.Model;
using static CodeDocs.Rendering.HtmlMarkup;

namespace CodeDocs.Rendering;

internal sealed class HtmlIndexes(ApiCatalog api, BuildOptions options)
{
    internal static string Uses(ApiCatalog api, TypeDocument type)
    {
        var b = new StringBuilder("<h1>Uses of " + Linked(Qualified(type),"../" + api.Links[type.Id]) + "</h1>");
        foreach (var g in api.Uses[type.Id].GroupBy(x => x.Kind).OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            b.Append($"<h2 id=\"{StableId.Anchor(g.Key)}\">{E(g.Key)} · {g.Count()}</h2>");
            b.Append(Table(["Project","Type","Declaration"], g.Select(x => Row(E(api.Projects[x.Owner.ProjectId].Name),
                Linked(Qualified(x.Owner),"../" + api.Links[x.Owner.Id]),
                Linked(api.Entries[x.Symbol.Id].Signature, "../" + api.Links[x.Symbol.Id])))));
        }
        return b.ToString();
    }

    internal Dictionary<string,(string Title,string Body)> Build()
    {
        var result = new Dictionary<string,(string Title,string Body)>();
        void Add(string path, string title, Func<string> body)
        {
            if (!options.Html.Pages.Contains(path)) return;
            var content = body();
            // Reserve index.html for the solution overview.
            if (content.Length > 0) result[path == "index" ? "alphabetical" : path] = (title,content);
        }
        string Members(string[] columns, Func<SymbolDocument,string?> cell)
        {
            var rows = new List<string>();
            foreach (var (owner,s) in api.Symbols)
                if (cell(s) is { } value)
                    rows.Add(Row(Linked(Qualified(owner),api.Links[owner.Id]),Linked(api.Entries[s.Id].Signature,api.Links[s.Id]),value));
            return rows.Count == 0 ? "" : Table(columns,rows);
        }
        Add("tree","Tree",Hierarchy);
        Add("index","Index",Alphabet);
        Add("obsolete","Obsolete",() => Members(["Type","Declaration","Diagnostic"],s => SymbolKinds.Obsolete(s) == null ? null : ObsoleteLabel(s)));
        Add("constants","Constants",() =>
        {
            var table = Members(["Type","Constant","Value"],s =>
            {
                if (s is not MemberDocument { ConstantValue: { } value } m) return null;
                var hex = m.Constant?.Value is sbyte or byte or short or ushort or int or uint or long or ulong
                    ? "0x" + ((IFormattable)m.Constant.Value).ToString("X", CultureInfo.InvariantCulture) : null;
                return "<code" + (hex == null ? "" : $" data-hex=\"{hex}\"") + ">" + E(value) + "</code>";
            });
            return table.Contains("data-hex=",StringComparison.Ordinal) ? "<label class=\"js\"><input id=\"hex\" type=\"checkbox\"> Hexadecimal</label>" + table : table;
        });
        Add("extensions","Extension Members",() => Members(["Defined in","Member","Target"],s =>
            s is MemberDocument { ExtensionTarget: { } t } ? Linked(t.Display,t.TargetId == null ? null : api.Links.Resolve(t.TargetId)) : null));
        Add("attributes","Attributes",AttributeIndex);
        Add("help","Help",() => """
            <h2>Navigation</h2><p>Use Contents for the current page and Explorer to browse projects, namespaces and types.
            Press <kbd>.</kbd> to filter the sidebar. Select a declaration to open its detail. Use the settings menu for density, theme, code wrapping and sidebar width.
            Press <kbd>Esc</kbd> to dismiss a preview or menu.</p>
            <h2>Reading</h2><p>Summary and detail filters are synchronized. Following a link reveals a hidden target.
            Uses counts distinct declarations per category in the visible API, excluding method bodies.</p>
            """ + (options.Html.Preview ? "<p>Hover over a symbol or focus a link and press <kbd>Alt</kbd> + <kbd>Enter</kbd> for its definition preview. On touchscreens, use the preview button beside the link.</p>" : "")
            + (options.Search ? SearchHelp : ""));
        return result;
    }

    private string AttributeIndex()
    {
        var items = new List<(string Name,string Row)>();
        void Add(IEnumerable<AttributeDocument> attributes, string target, string url)
        {
            foreach (var a in attributes)
            {
                var name = a.Type?.Display ?? a.Display;
                items.Add((name, Row(Linked(name, a.Type?.TargetId is { } id ? api.Links.Resolve(id) : null),
                    Linked(target,url),E(a.Target + ": " + a.Display))));
            }
        }
        foreach (var p in api.Doc.Projects) Add(p.Attributes,p.Name,HtmlPaths.Project(p));
        foreach (var (t,s) in api.Symbols)
        {
            var target = Qualified(t) + (s == t ? "" : "." + api.Entries[s.Id].Name);
            var url = api.Links[s.Id];
            Add(s.Attributes,target,url);
            foreach (var g in s.GenericParameters) Add(g.Attributes,target + " " + g.Name,url);
            if ((s as MemberDocument ?? (s as TypeDocument)?.DelegateSignature) is { } member)
            {
                if (s is TypeDocument) Add(member.Attributes,target,url);
                foreach (var g in member.ExtensionTypeParameters) Add(g.Attributes,target + " / extension " + g.Name,url);
                foreach (var g in Presentation.AttributeGroups(member)) Add(g.Attributes,target + " / " + g.Heading,url);
            }
        }
        return items.Count == 0 ? "" : Table(["Attribute","Applied to","Value"],items.OrderBy(x => x.Name,StringComparer.Ordinal).Select(x => x.Row));
    }

    private string Alphabet()
    {
        var groups = api.Entries.Values.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Scope, StringComparer.Ordinal).ThenBy(x => x.Url,StringComparer.Ordinal)
            .GroupBy(x => x.Name.Length == 0 ? "#" : x.Name.EnumerateRunes().First().ToString().ToUpperInvariant()).ToList();
        if (groups.Count == 0) return "";
        var b = new StringBuilder(string.Join(" · ",groups.Select(g => Linked(g.Key,"#" + StableId.Anchor(g.Key)))));
        foreach (var g in groups)
            b.Append($"<h2 id=\"{StableId.Anchor(g.Key)}\">{E(g.Key)}</h2>" + Table(["API","Scope","Summary"],
                g.Select(x => Row(Linked(x.Signature,x.Url),E(x.Scope),E(x.Summary)))));
        return b.ToString();
    }

    private string Hierarchy()
    {
        // Expand a node once. Other parents get a link, including in partial cyclic compilations.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var b = new StringBuilder();
        foreach (var t in api.Doc.Types.OrderBy(t => t.BaseType?.TargetId != null || t.Interfaces.Any(i => i.TargetId != null)))
        {
            if (seen.Contains(t.Id)) continue;
            var pending = new Stack<(TypeDocument Type,int Depth)>();
            pending.Push((t,0));
            while (pending.TryPop(out var item))
            {
                var (type,depth) = item;
                b.Append($"<div class=\"tree\" style=\"--depth:{Math.Min(depth,16)}\">" +
                    (depth == 0 ? "" : "↳ ") + Linked(Qualified(type),api.Links[type.Id]) + " · " + E(type.Kind) + "</div>");
                if (!seen.Add(type.Id)) continue;
                foreach (var u in api.Uses[type.Id].Where(x => x.Kind is "BaseType" or "Interface").Reverse())
                    pending.Push((u.Owner,depth+1));
            }
        }
        return b.ToString();
    }

    private const string SearchHelp = """
        <h2>Search</h2><p>Press <kbd>/</kbd> to search. Use ↑ and ↓ to select, Enter to open, or submit the query to see all matches.</p>
        <p>Use whitespace or AND for intersection, OR for alternatives, NOT for exclusion and parentheses for grouping.
        Quote phrases. Try <code>kind:method (returns:User OR returns:Account) NOT obsolete:true</code>,
        <code>Find(int)</code> or <code>name:/^Find(Async)?$/i</code>.</p>
        <p>Fields: name, kind, project, namespace, scope, summary, signature, param, returns, static, async, obsolete, implicit, generated, documented,
        extends, implements, attribute. Use true/false for flags. Try <code>documented:false implicit:false</code> for explicit
        declarations without an XML summary. Regex supports literals, anchors, character classes, grouping,
        alternatives and quantifiers. Lookarounds and backreferences are unavailable.</p>
        """;
}
