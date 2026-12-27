using CodeDocs.Model;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CodeDocs.Analysis;

// Roslyn provides linked tokens. Supply source modifiers and accessor details once, before rendering.
internal sealed class CSharpDeclarations(Func<ISymbol?, string?> resolve)
{
    private static readonly SymbolDisplayFormat Display = DeclarationFormat(SymbolDisplayTypeQualificationStyle.NameAndContainingTypes);
    private static readonly SymbolDisplayFormat QualifiedDisplay = DeclarationFormat(SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);
    internal static readonly SymbolDisplayFormat InheritedDisplay = DeclarationFormat(
        SymbolDisplayTypeQualificationStyle.NameAndContainingTypes, SymbolDisplayPropertyStyle.ShowReadWriteDescriptor);

    private static SymbolDisplayFormat DeclarationFormat(SymbolDisplayTypeQualificationStyle style,
        SymbolDisplayPropertyStyle properties = SymbolDisplayPropertyStyle.NameOnly) => new(
        typeQualificationStyle: style,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters | SymbolDisplayGenericsOptions.IncludeVariance | SymbolDisplayGenericsOptions.IncludeTypeConstraints,
        memberOptions: SymbolDisplayMemberOptions.IncludeAccessibility | SymbolDisplayMemberOptions.IncludeModifiers |
            SymbolDisplayMemberOptions.IncludeType | SymbolDisplayMemberOptions.IncludeParameters | SymbolDisplayMemberOptions.IncludeExplicitInterface |
            SymbolDisplayMemberOptions.IncludeRef | SymbolDisplayMemberOptions.IncludeConstantValue,
        parameterOptions: SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeName |
            SymbolDisplayParameterOptions.IncludeDefaultValue | SymbolDisplayParameterOptions.IncludeParamsRefOut | SymbolDisplayParameterOptions.IncludeExtensionThis,
        propertyStyle: properties,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers |
            SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
    internal static readonly SymbolDisplayFormat TypeDisplay = Display.WithGenericsOptions(
        SymbolDisplayGenericsOptions.IncludeTypeParameters | SymbolDisplayGenericsOptions.IncludeVariance);

    internal static string AccessibilityText(ISymbol symbol) => symbol is INamedTypeSymbol { IsFileLocal: true } ? "file" : symbol.DeclaredAccessibility switch
    {
        Accessibility.Public => "public", Accessibility.Private => "private", Accessibility.Internal => "internal",
        Accessibility.Protected => "protected", Accessibility.ProtectedOrInternal => "protected internal",
        Accessibility.ProtectedAndInternal => "private protected", _ => ""
    };

    internal IReadOnlyList<TextPart> Parts(ISymbol symbol, bool typeOnly = false, bool qualify = false) =>
        symbol.ToDisplayParts(qualify ? QualifiedDisplay : typeOnly ? TypeDisplay : Display)
        .Select(p => new TextPart(p.ToString(), resolve(p.Symbol))).ToArray();

    internal IReadOnlyList<TextPart> TypeDeclaration(INamedTypeSymbol type, IReadOnlyList<string> typeModifiers,
        IReadOnlyList<GenericParameterDocument> generics)
    {
        if (type.TypeKind == TypeKind.Delegate)
        {
            var format = new SymbolDisplayFormat(
                typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
                genericsOptions: Display.GenericsOptions, memberOptions: Display.MemberOptions,
                parameterOptions: Display.ParameterOptions, delegateStyle: SymbolDisplayDelegateStyle.NameAndSignature,
                kindOptions: SymbolDisplayKindOptions.IncludeTypeKeyword, miscellaneousOptions: Display.MiscellaneousOptions);
            return type.ToDisplayParts(format).Select(p => new TextPart(p.ToString(), resolve(p.Symbol))).ToArray();
        }
        var parts = new List<TextPart>();
        var modifiers = typeModifiers.Where(m => m is not ("public" or "private" or "internal" or "protected" or "file"));
        var prefix = string.Join(" ", new[] { AccessibilityText(type) }.Concat(modifiers).Where(m => m.Length > 0));
        var keyword = type.IsRecord ? (type.TypeKind == TypeKind.Struct ? "record struct" : "record") : type.TypeKind.ToString().ToLowerInvariant();
        parts.Add(new(prefix + (prefix.Length > 0 ? " " : "") + keyword + " "));
        parts.Add(new(Escape(type.Name), resolve(type)));
        if (type.TypeParameters.Length > 0)
        {
            parts.Add(new("<"));
            for (var i = 0; i < type.TypeParameters.Length; i++)
            {
                if (i > 0) parts.Add(new(", "));
                var parameter = type.TypeParameters[i];
                parts.Add(new((parameter.Variance == VarianceKind.None ? "" : parameter.Variance.ToString().ToLowerInvariant() + " ") + Escape(parameter.Name)));
            }
            parts.Add(new(">"));
        }
        var primary = type.InstanceConstructors.FirstOrDefault(IsPrimary);
        if (primary is not null)
        {
            parts.Add(new("("));
            for (var i = 0; i < primary.Parameters.Length; i++)
            {
                if (i > 0) parts.Add(new(", "));
                parts.AddRange(Parts(primary.Parameters[i]));
            }
            parts.Add(new(")"));
        }
        var bases = new List<ITypeSymbol>();
        if (type.BaseType is { SpecialType: not (SpecialType.System_Object or SpecialType.System_ValueType or SpecialType.System_Enum) } baseType) bases.Add(baseType);
        if (type.TypeKind == TypeKind.Enum && type.EnumUnderlyingType is { SpecialType: not SpecialType.System_Int32 } underlying) bases.Add(underlying);
        bases.AddRange(type.Interfaces);
        if (bases.Count > 0)
        {
            parts.Add(new(" : "));
            for (var i = 0; i < bases.Count; i++) { if (i > 0) parts.Add(new(", ")); parts.AddRange(Parts(bases[i], true)); }
        }
        foreach (var generic in generics.Where(g => g.ConstraintItems.Count > 0))
        {
            parts.Add(new("\n    where " + generic.Name + " : "));
            parts.AddRange(generic.Constraints);
        }
        return parts;
    }

    internal IReadOnlyList<TextPart> MemberDeclaration(ISymbol symbol, bool qualify, IReadOnlyList<string> modifiers,
        IReadOnlyList<string> accessors, IParameterSymbol? receiver, IReadOnlyList<GenericParameterDocument> blockGenerics)
    {
        var declaration = Parts(symbol, qualify: qualify).ToList();
        var insertion = 0;
        while (insertion < declaration.Count && (string.IsNullOrWhiteSpace(declaration[insertion].Text) || PrefixModifiers.Contains(declaration[insertion].Text))) insertion++;
        foreach (var modifier in modifiers.Where(m => m is "async" or "unsafe" or "partial" or "scoped"))
            if (!declaration.Any(p => p.Text == modifier)) declaration.Insert(insertion++, new(modifier + " "));
        if (accessors.Count > 0)
            declaration.Add(new(" { " + string.Join(" ", accessors) + " }"));
        if (receiver != null)
        {
            ExtensionBlocks.Wrap(declaration, string.IsNullOrEmpty(receiver.Name)
                ? Parts(receiver.Type, true, qualify) : Parts(receiver, qualify: qualify), blockGenerics);
        }
        return declaration;
    }

    private static readonly string[] PrefixModifiers = ["public", "protected", "internal", "private", "file", "new", "static",
        "abstract", "virtual", "sealed", "override", "readonly", "extern", "required", "volatile", "const"];

    internal static IReadOnlyList<string> Accessors(IPropertySymbol property) => new[] { property.GetMethod, property.SetMethod }.Where(m => m is not null).Select(m =>
        (m!.DeclaredAccessibility != property.DeclaredAccessibility ? AccessibilityText(m) + " " : "") +
        (m.MethodKind == MethodKind.PropertyGet ? "get;" : m.IsInitOnly ? "init;" : "set;")).ToArray();

    internal static bool IsPrimary(IMethodSymbol method) => method.MethodKind == MethodKind.Constructor && method.DeclaringSyntaxReferences.Any(r => r.GetSyntax() is TypeDeclarationSyntax { ParameterList: not null });
    private static string Escape(string name) => SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ? "@" + name : name;

    internal static IReadOnlyList<string> Modifiers(ISymbol symbol)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        var references = DeclarationReferences(symbol);
        foreach (var syntax in references.Select(r => r.GetSyntax()))
        {
            var tokens = syntax switch
            {
                MemberDeclarationSyntax m => m.Modifiers,
                VariableDeclaratorSyntax v when v.Parent?.Parent is MemberDeclarationSyntax m => m.Modifiers,
                _ => default
            };
            foreach (var token in tokens) set.Add(token.ValueText);
        }
        if (symbol.IsStatic) set.Add("static");
        if (symbol.IsAbstract && symbol is not INamedTypeSymbol { IsStatic: true } && symbol is not INamedTypeSymbol { TypeKind: TypeKind.Interface }) set.Add("abstract");
        if (symbol.IsVirtual) set.Add("virtual");
        if (symbol.IsOverride) set.Add("override");
        if (symbol.IsSealed && symbol is not INamedTypeSymbol { IsStatic: true } && symbol is not INamedTypeSymbol { TypeKind: TypeKind.Struct or TypeKind.Enum or TypeKind.Delegate }) set.Add("sealed");
        if (symbol is INamedTypeSymbol { IsReadOnly: true }) set.Add("readonly");
        if (symbol is INamedTypeSymbol { IsRefLikeType: true }) set.Add("ref");
        if (symbol is IFieldSymbol { IsVolatile: true }) set.Add("volatile");
        if (symbol is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true }) set.Add("required");
        string[] order = ["public", "protected", "internal", "private", "file", "new", "static", "abstract", "virtual", "sealed", "override", "readonly", "ref", "required", "volatile", "unsafe", "async", "extern", "partial", "scoped", "const"];
        return set.OrderBy(s => Array.IndexOf(order, s) is var index && index >= 0 ? index : int.MaxValue).ThenBy(s => s, StringComparer.Ordinal).ToArray();
    }

    internal static IEnumerable<SyntaxReference> DeclarationReferences(ISymbol symbol)
    {
        ISymbol? implementation = symbol switch
        {
            IMethodSymbol method => method.PartialImplementationPart,
            IPropertySymbol property => property.PartialImplementationPart,
            IEventSymbol @event => @event.PartialImplementationPart,
            _ => null
        };
        return implementation is null ? symbol.DeclaringSyntaxReferences
            : symbol.DeclaringSyntaxReferences.Concat(implementation.DeclaringSyntaxReferences);
    }
}
