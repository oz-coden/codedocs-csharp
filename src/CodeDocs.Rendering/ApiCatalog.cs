using CodeDocs.Model;

namespace CodeDocs.Rendering;

internal sealed record HtmlEntry : SearchEntry
{
    internal HtmlEntry(SearchEntry entry, string url) : base(entry) => Url = url;
    public string Url { get; }
    public bool? Documented => Implicit.HasValue ? HasSummary : null;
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
    public Dictionary<string, HtmlEntry> Entries { get; }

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
            x => new HtmlEntry(SearchEntry.Create(Projects[x.Owner.ProjectId], x.Owner, x.Symbol), Links[x.Symbol.Id]), StringComparer.Ordinal);
        Uses = Symbols.SelectMany(x => DeclarationReferences.From(x.Symbol).Distinct()
                .Where(r => r.Id != x.Symbol.Id && Types.ContainsKey(r.Id))
                .Select(r => (r.Id, Use: new Usage(r.Kind, x.Owner, x.Symbol))))
            .ToLookup(x => x.Id, x => x.Use, StringComparer.Ordinal);
    }

    internal static readonly string[] Order = ["Constants","Fields","Enum Members","Constructors","Properties",
        "Indexers","Events","Methods","Extension Methods","Explicit Interface Implementations","Operators","Conversions"];

    internal static IEnumerable<IGrouping<string,MemberDocument>> Groups(TypeDocument t) =>
        t.Members.OrderBy(m => m.Name, StringComparer.Ordinal).ThenBy(m => m.Parameters.Count)
            .ThenBy(m => string.Join(",", m.Parameters.Select(p => p.Type.Display)), StringComparer.Ordinal)
            .ThenBy(m => m.Id, StringComparer.Ordinal).GroupBy(SymbolKinds.Category).OrderBy(g => Array.IndexOf(Order, g.Key));
}
