using CodeDocs.Model;
using Microsoft.CodeAnalysis;

namespace CodeDocs.Analysis;

internal sealed class VisibilityPolicy(Visibility visibility)
{
    internal bool Visible(ISymbol symbol)
    {
        if (visibility == Visibility.All) return true;
        if (symbol is INamedTypeSymbol { IsFileLocal: true }) return false;
        for (var container = symbol.ContainingType; container is not null; container = container.ContainingType)
            if (!container.IsExtension && (container.IsFileLocal || !VisibleAccessibility(container.DeclaredAccessibility))) return false;
        if (VisibleAccessibility(symbol.DeclaredAccessibility)) return true;
        return ExplicitSymbols(symbol).Any(s => VisibleAccessibility(s.DeclaredAccessibility) && Visible(s.ContainingType));
    }
    internal bool VisibleAccessibility(Accessibility accessibility) => visibility switch
    {
        Visibility.Public => accessibility == Accessibility.Public,
        Visibility.Api => accessibility is Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal,
        Visibility.NonPrivate => accessibility is not (Accessibility.Private or Accessibility.NotApplicable),
        _ => true
    };

    internal IEnumerable<ISymbol> VisibleMembers(INamedTypeSymbol type) => ApiMembers(type).Where(Visible);

    internal static IEnumerable<ISymbol> ApiMembers(INamedTypeSymbol type) => ExtensionBlocks.MembersOf(type).Where(m => m switch
    {
        INamedTypeSymbol => false,
        IMethodSymbol method => method.PartialDefinitionPart is null && method.MethodKind is
            MethodKind.Ordinary or MethodKind.Constructor or MethodKind.StaticConstructor or MethodKind.Destructor or
            MethodKind.UserDefinedOperator or MethodKind.Conversion or MethodKind.ExplicitInterfaceImplementation,
        IFieldSymbol field => field.AssociatedSymbol is null && field.Name != "value__",
        IPropertySymbol property => property.PartialDefinitionPart is null,
        IEventSymbol @event => @event.PartialDefinitionPart is null,
        _ => false
    });

    internal static IEnumerable<ISymbol> ExplicitSymbols(ISymbol symbol) => symbol switch
    {
        IMethodSymbol m => m.ExplicitInterfaceImplementations,
        IPropertySymbol p => p.ExplicitInterfaceImplementations,
        IEventSymbol e => e.ExplicitInterfaceImplementations,
        _ => []
    };
}
