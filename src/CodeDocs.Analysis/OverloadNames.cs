using Microsoft.CodeAnalysis;

namespace CodeDocs.Analysis;

// Compare call shapes without parameter names, defaults, attributes or return types.
// Roslyn writes the qualified parts, keeping each type's link and C# syntax intact.
internal static class OverloadNames
{
    private static SymbolDisplayFormat Format(SymbolDisplayTypeQualificationStyle style) => new(
        typeQualificationStyle: style,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        memberOptions: SymbolDisplayMemberOptions.IncludeParameters | SymbolDisplayMemberOptions.IncludeExplicitInterface,
        parameterOptions: SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeParamsRefOut,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

    private static readonly SymbolDisplayFormat Short = Format(SymbolDisplayTypeQualificationStyle.NameAndContainingTypes);
    private static readonly SymbolDisplayFormat Full = Format(SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

    private static string Call(ISymbol member, SymbolDisplayFormat format)
    {
        var receiver = member.ContainingType is { IsExtension: true } block ? block.ExtensionParameter?.Type : null;
        return receiver?.ToDisplayString(format) + "|" + member.ToDisplayString(format);
    }

    internal static HashSet<ISymbol> Collisions(ISymbol[] members)
    {
        var result = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        foreach (var overloads in members.Where(m => m is IMethodSymbol or IPropertySymbol)
                     .GroupBy(m => m.Name, StringComparer.Ordinal).Where(g => g.Count() > 1))
        foreach (var group in overloads.GroupBy(m => Call(m, Short), StringComparer.Ordinal))
            if (group.Count() > 1 && group.Select(m => Call(m, Full)).Distinct(StringComparer.Ordinal).Skip(1).Any())
                result.UnionWith(group);
        return result;
    }
}
