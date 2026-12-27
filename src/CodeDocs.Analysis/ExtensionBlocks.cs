using CodeDocs.Model;
using Microsoft.CodeAnalysis;

namespace CodeDocs.Analysis;

// Keep the author's member on the declaring static class. The generated
// grouping types and the callable implementation methods are compiler details.
internal static class ExtensionBlocks
{
    internal static IEnumerable<ISymbol> MembersOf(INamedTypeSymbol type)
    {
        var members = type.GetMembers();
        if (!type.IsStatic)
            return members;
        var blocks = members.OfType<INamedTypeSymbol>().Where(t => t.IsExtension).ToArray();
        if (blocks.Length == 0) return members;
        var declared = blocks.SelectMany(b => b.GetMembers()).ToArray();
        var implementations = declared.OfType<IMethodSymbol>()
            .Select(m => m.AssociatedExtensionImplementation)
            .OfType<IMethodSymbol>().ToHashSet<ISymbol>(SymbolEqualityComparer.Default);
        return members.Where(m => !implementations.Contains(m)).Concat(declared);
    }

    internal static void Wrap(List<TextPart> declaration,
        IReadOnlyList<TextPart> parameter, IReadOnlyList<GenericParameterDocument> generics)
    {
        var prefix = new List<TextPart> { new("extension") };
        if (generics.Count > 0)
            prefix.Add(new("<" + string.Join(", ", generics.Select(g => g.Name)) + ">"));
        prefix.Add(new("("));
        prefix.AddRange(parameter);
        prefix.Add(new(")"));
        foreach (var g in generics.Where(g => g.Constraints.Count != 0))
        {
            prefix.Add(new(" where " + g.Name + " : "));
            prefix.AddRange(g.Constraints);
        }
        prefix.Add(new(" { "));
        declaration.InsertRange(0, prefix);
        declaration.Add(new(" }"));
    }
}
