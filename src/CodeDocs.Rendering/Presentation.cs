using CodeDocs.Model;

namespace CodeDocs.Rendering;

internal static class Presentation
{
    private static readonly string[] Categories = ["Constructors", "Fields", "Enum Members", "Properties", "Indexers", "Events", "Methods", "Explicit Interface Implementations", "Operators", "Conversions"];

    internal static string Signature(SymbolDocument symbol) => string.Concat(symbol.Declaration.Select(p => p.Text));

    internal static IEnumerable<(string Heading, IEnumerable<InheritedMemberDocument> Items)> Inherited(TypeDocument type) =>
        type.InheritedMembers.GroupBy(m => (m.DeclaringType, m.TypeId, m.Category))
            .Select(g => (g.Key.Category + " inherited from " + g.Key.DeclaringType, g.AsEnumerable()));

    internal static IEnumerable<(string Heading, IReadOnlyList<AttributeDocument> Attributes)> AttributeGroups(MemberDocument member)
    {
        if (member.ExtensionReceiver is { Attributes.Count: > 0 } receiver)
            yield return ("Attributes on extension receiver", receiver.Attributes);
        foreach (var p in member.Parameters.Where(p => p.Attributes.Count > 0))
            yield return ("Attributes on parameter " + p.Name, p.Attributes);
        foreach (var a in member.AccessorDetails)
        {
            if (a.Attributes.Count > 0) yield return ("Attributes on " + a.Kind, a.Attributes);
            foreach (var p in a.Parameters.Where(p => p.Attributes.Count > 0))
                yield return ("Attributes on " + a.Kind + " parameter " + p.Name, p.Attributes);
        }
    }

    internal static IEnumerable<TypeDocument> OrderTypes(IEnumerable<TypeDocument> types) =>
        types.OrderBy(t => t.Name, StringComparer.Ordinal).ThenBy(t => t.Id, StringComparer.Ordinal);

    // Stable traversal order shared by live inspection, saved queries and the browser search index.
    internal static IEnumerable<SymbolDocument> Declarations(TypeDocument type)
    {
        yield return type;
        foreach (var group in MemberGroups(type))
            foreach (var member in group.Members) yield return member;
    }

    internal static IReadOnlyList<(string Category, MemberDocument[] Members)> MemberGroups(TypeDocument type)
    {
        var lookup = type.Members.ToLookup(m => m.Category, StringComparer.Ordinal);
        return Categories.Concat(lookup.Select(g => g.Key).Except(Categories).Order(StringComparer.Ordinal))
            .Where(lookup.Contains).Select(c => (c, lookup[c].ToArray())).ToArray();
    }
}

// The renderers supply their own type paths; symbol identity and member ownership are format-independent.
internal sealed class SymbolLinks
{
    private readonly Dictionary<string, string> links = new(StringComparer.Ordinal);

    public SymbolLinks(SolutionDocument document, Func<TypeDocument, string> typePath)
    {
        foreach (var type in document.Types)
        {
            var path = typePath(type);
            links[type.Id] = path + "#" + type.Anchor;
            foreach (var member in type.Members) links[member.Id] = path + "#" + member.Anchor;
        }
    }

    public string this[string id] => links[id];
    public string? Resolve(string id, string prefix = "") => links.TryGetValue(id, out var url) ? prefix + url : null;
}
