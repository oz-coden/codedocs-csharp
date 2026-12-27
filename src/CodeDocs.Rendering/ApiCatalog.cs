using CodeDocs.Model;


namespace CodeDocs.Rendering;

// The same projection feeds inspect and the standalone browser index.
internal sealed record SearchEntry(string Name, string Scope, string Summary, string Url, string Kind,
    string Project, string Namespace, string Signature = "", string Call = "", string Returns = "",
    string[]? Param = null, string[]? Attribute = null, string Extends = "", string[]? Implements = null,
    bool Static = false, bool Async = false, bool Obsolete = false)
{
    internal static SearchEntry Create(ProjectDocument project, TypeDocument type, SymbolDocument symbol, string url)
    {
        var m = symbol as MemberDocument;
        var qualified = type.Namespace.Length == 0 ? type.Name : type.Namespace + "." + type.Name;
        var name = m?.Category == "Constructors" ? type.Name : symbol.Name;
        var args = (m?.Parameters ?? type.DelegateSignature?.Parameters ?? []).Select(p => p.Type.Display).ToArray();
        return new(name, m == null ? type.Namespace : qualified, DocumentationContent.Summary(symbol.Documentation), url,
            ApiCatalog.Singular(m == null ? type.Kind : ApiCatalog.Category(m)), project.Name, type.Namespace,
            Presentation.Signature(symbol).ReplaceLineEndings(" "), m == null ? "" : name + "(" + string.Join(",", args) + ")",
            m?.ValueType?.Display ?? type.DelegateSignature?.ValueType?.Display ?? "", args,
            symbol.Attributes.Select(a => a.Type?.Display ?? a.Display).ToArray(),
            m == null ? type.BaseType?.Display ?? "" : "", m == null ? type.Interfaces.Select(i => i.Display).ToArray() : [],
            symbol.Modifiers.Contains("static"), symbol.Modifiers.Contains("async"), ApiCatalog.Obsolete(symbol) != null);
    }
}

internal sealed record Usage(string Kind, TypeDocument Owner, SymbolDocument Symbol);

internal sealed class ApiCatalog
{
    public SolutionDocument Doc { get; }
    public SymbolLinks Links { get; }
    public Dictionary<string, TypeDocument> Types { get; }
    public Dictionary<string, ProjectDocument> Projects { get; }
    public ILookup<string, TypeDocument> ByNamespace { get; }
    public ILookup<string, TypeDocument> ByProject { get; }
    public ILookup<string?, TypeDocument> Nested { get; }
    public ILookup<string, Usage> Uses { get; }
    public (TypeDocument Owner, SymbolDocument Symbol)[] Symbols { get; }
    public Dictionary<string, SearchEntry> Entries { get; }

    public ApiCatalog(SolutionDocument doc)
    {
        Doc = doc;
        Links = new(doc, t => "types/" + t.Anchor + ".html");
        Types = doc.Types.ToDictionary(t => t.Id, StringComparer.Ordinal);
        Projects = doc.Projects.ToDictionary(p => p.Id, StringComparer.Ordinal);
        ByNamespace = doc.Types.ToLookup(t => t.Namespace);
        ByProject = doc.Types.ToLookup(t => t.ProjectId);
        Nested = doc.Types.ToLookup(t => t.ContainingTypeId);
        Symbols = doc.Types.SelectMany(t => Presentation.MemberGroups(t).SelectMany(g => g.Members)
            .Cast<SymbolDocument>().Prepend(t).Select(s => (Owner: t, Symbol: s))).ToArray();
        Entries = Symbols.ToDictionary(x => x.Symbol.Id,
            x => SearchEntry.Create(Projects[x.Owner.ProjectId], x.Owner, x.Symbol, Links[x.Symbol.Id]), StringComparer.Ordinal);
        Uses = Symbols.SelectMany(x => References(x.Symbol).Distinct()
                .Where(r => r.Id != x.Symbol.Id && Types.ContainsKey(r.Id))
                .Select(r => (r.Id, Use: new Usage(r.Kind, x.Owner, x.Symbol))))
            .ToLookup(x => x.Id, x => x.Use, StringComparer.Ordinal);
    }

    private static IEnumerable<(string Id,string Kind)> References(SymbolDocument symbol)
    {
        foreach (var r in symbol.Relationships)
        {
            if (r.Type.TargetId is { } target) yield return (target, r.Kind);
            foreach (var child in Children(r.Type))
                if (child.TargetId != null) yield return (child.TargetId, "Type component");
        }
        if (symbol is MemberDocument { ExtensionTarget.TargetId: { } extended }) yield return (extended, "Extension");
    }

    private static IEnumerable<TypeReference> Children(TypeReference t)
    {
        IEnumerable<TypeReference> direct = t.Arguments.Concat(t.TupleElements.Select(e => e.Type))
            .Concat(new[] { t.ContainingType, t.ElementType, t.PointedAtType }.OfType<TypeReference>());
        if (t.FunctionPointer is { } f)
            direct = direct.Append(f.ReturnType).Concat(f.Parameters.Select(x => x.Type));
        foreach (var part in direct)
        {
            yield return part;
            foreach (var nested in Children(part)) yield return nested;
        }
    }

    internal static AttributeDocument? Obsolete(SymbolDocument symbol) =>
        symbol.Attributes.FirstOrDefault(a => a.Type is { Namespace: "System", Name: "ObsoleteAttribute" });

    internal static string Category(MemberDocument m) => m switch
    {
        { Category: "Fields", Constant: not null } => "Constants",
        { IsExtensionMethod: true } => "Extension Methods",
        _ => m.Category
    };

    internal static string Singular(string kind) => kind switch
    {
        "Classes" => "Class", "Properties" => "Property", "Record structs" => "Record struct",
        "Extension Methods" => "Extension", "Explicit Interface Implementations" => "Explicit",
        _ => kind.TrimEnd('s')
    };

    internal static readonly string[] Order = ["Constants","Fields","Enum Members","Constructors","Properties",
        "Indexers","Events","Methods","Extension Methods","Explicit Interface Implementations","Operators","Conversions"];

    internal static IEnumerable<IGrouping<string,MemberDocument>> Groups(TypeDocument t) =>
        t.Members.OrderBy(m => m.Name, StringComparer.Ordinal).ThenBy(m => m.Parameters.Count)
            .ThenBy(m => string.Join(",", m.Parameters.Select(p => p.Type.Display)), StringComparer.Ordinal)
            .ThenBy(m => m.Id, StringComparer.Ordinal).GroupBy(Category).OrderBy(g => Array.IndexOf(Order, g.Key));
}
