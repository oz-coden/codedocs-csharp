using System.Collections.Immutable;
using CodeDocs.Model;
using Microsoft.CodeAnalysis;
using static CodeDocs.Analysis.CSharpDeclarations;
using static CodeDocs.Analysis.VisibilityPolicy;

namespace CodeDocs.Analysis;

// Keep all resolution and caches scoped to one compilation. The symbol index is already complete.
internal sealed class SymbolReader
{
    private readonly CompilationUnit unit;
    private readonly VisibilityPolicy policy;
    private readonly SymbolIndex index;
    private readonly List<DiagnosticDocument> diagnostics;
    private readonly Func<string, string> relative;
    private readonly AttributeReader attributes;
    private readonly XmlDocumentationReader documentation;
    private readonly CSharpDeclarations declarations;

    internal SymbolReader(CompilationUnit unit, VisibilityPolicy policy, SymbolIndex index,
        List<DiagnosticDocument> diagnostics, Func<string, string> relative)
    {
        this.unit = unit;
        this.policy = policy;
        this.index = index;
        this.diagnostics = diagnostics;
        this.relative = relative;
        attributes = new(unit.Compilation, TypeRef, Resolve);
        documentation = new(unit.Compilation, Resolve, diagnostics);
        declarations = new(Resolve);
    }

    private string Id(ISymbol symbol) => SymbolIndex.Id(unit, symbol);
    private string? Resolve(ISymbol? symbol) => index.Resolve(unit.Compilation, symbol);
    internal IReadOnlyList<AttributeDocument> AssemblyAttributes => attributes.Read(unit.Compilation.Assembly);

    internal TypeDocument[] Read(INamedTypeSymbol[] types) =>
        Unambiguous(types).Select(BuildType).OrderBy(t => t.Id, StringComparer.Ordinal).ToArray();

    // A broken compilation may expose multiple declarations with the same documentation ID.
    // Keep unrelated symbols, and avoid selecting an arbitrary declaration for this ID.
    private IEnumerable<T> Unambiguous<T>(IEnumerable<T> symbols) where T : ISymbol
    {
        foreach (var group in symbols.GroupBy(s => Id(s), StringComparer.Ordinal))
        {
            if (!group.Skip(1).Any()) yield return group.First();
            else diagnostics.Add(new("Error", "CDID001", "Ambiguous declarations omitted: " + group.Key));
        }
    }

    private TypeDocument BuildType(INamedTypeSymbol type)
    {
        var visible = Unambiguous(policy.VisibleMembers(type)).ToArray();
        var qualify = OverloadNames.Collisions(visible);
        var members = visible.Select(m => BuildMember(m, qualify.Contains(m))).OrderBy(m => m.Id, StringComparer.Ordinal).ToArray();
        var modifiers = Modifiers(type);
        var generics = Generics(type.TypeParameters);
        var annotations = attributes.Read(type);
        var baseType = type.BaseType is null ? null : TypeRef(type.BaseType);
        var interfaces = type.Interfaces.Select(TypeRef).ToArray();
        var invoke = type.DelegateInvokeMethod is null ? null : BuildMember(type.DelegateInvokeMethod);
        var relations = new SymbolRelationships();
        if (baseType != null) relations.Add("BaseType", baseType);
        foreach (var implemented in interfaces) relations.Add("Interface", implemented);
        if (invoke != null) relations.AddDelegate(invoke);
        relations.AddGenerics(generics);
        relations.AddAttributes(annotations);
        return new()
        {
            Id = Id(type), DocumentationId = type.GetDocumentationCommentId() ?? "", Name = type.ToDisplayString(TypeDisplay),
            Namespace = type.ContainingNamespace.IsGlobalNamespace ? "" : type.ContainingNamespace.ToDisplayString(),
            ProjectId = SymbolIndex.ProjectId(unit), Kind = Kind(type), Accessibility = AccessibilityText(type),
            Declaration = declarations.TypeDeclaration(type, modifiers, generics), Modifiers = modifiers,
            Declarations = Sources(type), Attributes = annotations, Documentation = documentation.Read(type),
            GenericParameters = generics, Relationships = relations.Items, IsImplicitlyDeclared = type.IsImplicitlyDeclared,
            ContainingTypeId = Resolve(type.ContainingType), BaseType = baseType, Interfaces = interfaces,
            EnumUnderlyingType = type.EnumUnderlyingType is { } storage ? TypeRef(storage) : null,
            Members = members, InheritedMembers = Inherited(type), DelegateSignature = invoke
        };
    }

    private MemberDocument BuildMember(ISymbol symbol, bool qualify = false)
    {
        var id = Id(symbol);
        var method = symbol as IMethodSymbol;
        var property = symbol as IPropertySymbol;
        var block = symbol.ContainingType is { IsExtension: true } extension ? extension : null;
        var receiver = block?.ExtensionParameter is { } parameter ? Parameter(parameter) : null;
        var blockGenerics = Generics(block?.TypeParameters ?? []);
        var generics = Generics(method?.TypeParameters ?? []);
        var parameters = (method?.Parameters ?? property?.Parameters ?? []).Select(Parameter).ToArray();
        var valueType = symbol switch
        {
            IMethodSymbol m => TypeRef(m.ReturnType), IPropertySymbol p => TypeRef(p.Type),
            IFieldSymbol f => TypeRef(f.Type), IEventSymbol e => TypeRef(e.Type), _ => null
        };
        var modifiers = Modifiers(symbol);
        var annotations = attributes.Read(symbol);
        var accessors = property is null ? [] : Accessors(property);
        var details = AccessorSymbols(symbol).Select(a => new AccessorDocument(
            a.MethodKind.ToString(), AccessibilityText(a), attributes.Read(a), Modifiers(a))
            { Parameters = a.Parameters.Select(Parameter).ToArray() }).ToArray();
        var constant = symbol is IFieldSymbol { HasConstantValue: true } field
            ? attributes.Value(field.Type, field.ConstantValue) : null;

        var relations = new SymbolRelationships(id);
        relations.AddParameters(parameters, method?.MethodKind == MethodKind.Constructor);
        if (valueType != null) relations.Add(method != null ? "ReturnType" : symbol.Kind + "Type", valueType);
        relations.AddGenerics(blockGenerics);
        relations.AddGenerics(generics);
        relations.AddAttributes(annotations);
        if (receiver != null) relations.AddAttributes(receiver.Attributes);
        foreach (var accessor in details)
        {
            relations.AddAttributes(accessor.Attributes);
            foreach (var p in accessor.Parameters) relations.AddAttributes(p.Attributes);
        }

        return new()
        {
            Id = id, DocumentationId = symbol.GetDocumentationCommentId() ?? "", Name = symbol.Name,
            Accessibility = AccessibilityText(symbol), Category = Category(symbol), Modifiers = modifiers,
            Declaration = declarations.MemberDeclaration(symbol, qualify, modifiers, accessors, block?.ExtensionParameter, blockGenerics),
            Declarations = Sources(symbol), Attributes = annotations, Documentation = documentation.Read(symbol),
            ExtensionTypeParameters = blockGenerics, GenericParameters = generics, Relationships = relations.Items,
            IsImplicitlyDeclared = symbol.IsImplicitlyDeclared, ValueType = valueType, Parameters = parameters,
            ExplicitImplementations = ExplicitSymbols(symbol).Select(s => Resolve(s) ?? s.GetDocumentationCommentId() ?? s.ToDisplayString()).ToArray(),
            Accessors = accessors, AccessorDetails = details, ConstantValue = constant?.Display, Constant = constant,
            ReturnRefKind = method?.RefKind.ToString() ?? property?.RefKind.ToString(),
            IsExtensionMethod = method is { IsExtensionMethod: true } || (receiver != null && method?.MethodKind == MethodKind.Ordinary),
            ExtensionReceiver = receiver,
            ExtensionTarget = receiver?.Type ?? (method is { IsExtensionMethod: true, Parameters.Length: > 0 } ? parameters[0].Type : null),
            UsesQualifiedNames = qualify, IsPrimaryConstructor = method is not null && IsPrimary(method)
        };
    }

    private static IEnumerable<IMethodSymbol> AccessorSymbols(ISymbol symbol) => (symbol switch
    {
        IPropertySymbol p => new[] { p.GetMethod, p.SetMethod },
        IEventSymbol e => new[] { e.AddMethod, e.RemoveMethod, e.RaiseMethod },
        _ => Array.Empty<IMethodSymbol?>()
    }).OfType<IMethodSymbol>();

    private ParameterDocument Parameter(IParameterSymbol p)
    {
        var value = p.HasExplicitDefaultValue ? attributes.Value(p.Type, p.ExplicitDefaultValue) : null;
        return new(p.Name, TypeRef(p.Type), p.RefKind.ToString(), p.ScopedKind.ToString(),
            p.IsParams, p.IsOptional, value?.Display, attributes.Read(p)) { Default = value };
    }

    private IReadOnlyList<GenericParameterDocument> Generics(ImmutableArray<ITypeParameterSymbol> parameters) => parameters.Select(p =>
    {
        var details = new List<GenericConstraintDocument>();
        void Keyword(string kind, string text) => details.Add(new(kind, text, null, [new(text)]));
        if (p.HasUnmanagedTypeConstraint) Keyword("Unmanaged", "unmanaged");
        else if (p.HasValueTypeConstraint) Keyword("ValueType", "struct");
        else if (p.HasReferenceTypeConstraint) Keyword("ReferenceType", p.ReferenceTypeConstraintNullableAnnotation == NullableAnnotation.Annotated ? "class?" : "class");
        if (p.HasNotNullConstraint) Keyword("NotNull", "notnull");
        details.AddRange(p.ConstraintTypes.Select(t => new GenericConstraintDocument("Type", t.ToDisplayString(TypeDisplay), TypeRef(t), declarations.Parts(t, true))));
        if (p.HasConstructorConstraint) Keyword("Constructor", "new()");
        if (p.AllowsRefLikeType) Keyword("AllowsRefLikeType", "allows ref struct");
        var parts = new List<TextPart>();
        foreach (var item in details) { if (parts.Count > 0) parts.Add(new(", ")); parts.AddRange(item.Declaration); }
        return new GenericParameterDocument(p.Name, p.Variance.ToString(), parts, details.Select(i => i.Display).ToArray(), attributes.Read(p))
        { ConstraintDetails = details };
    }).ToArray();

    private static readonly SymbolDisplayFormat QualifiedType = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers |
            SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    private TypeReference TypeRef(ITypeSymbol symbol) => new(symbol.ToDisplayString(TypeDisplay), Resolve(symbol), symbol.TypeKind.ToString(),
        symbol switch
        {
            INamedTypeSymbol { IsTupleType: false } n => n.TypeArguments.Select(TypeRef).ToArray(),
            _ => []
        }, symbol.NullableAnnotation.ToString())
    {
        QualifiedName = symbol.ToDisplayString(QualifiedType),
        Name = symbol.Name, MetadataName = symbol.MetadataName,
        Namespace = symbol.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() : "",
        AssemblyIdentity = symbol.ContainingAssembly?.Identity.ToString(),
        IsValueType = symbol.IsValueType, IsReferenceType = symbol.IsReferenceType,
        IsNativeInteger = symbol.IsNativeIntegerType,
        IsUnboundGenericType = symbol is INamedTypeSymbol { IsUnboundGenericType: true },
        ContainingType = symbol is INamedTypeSymbol { ContainingType: { } container } ? TypeRef(container) : null,
        TupleElements = symbol is INamedTypeSymbol { IsTupleType: true } tuple
            ? tuple.TupleElements.Select(e => new TupleElementDocument(e.Name, e.IsExplicitlyNamedTupleElement, TypeRef(e.Type))).ToArray() : [],
        ArrayRank = (symbol as IArrayTypeSymbol)?.Rank, IsSZArray = (symbol as IArrayTypeSymbol)?.IsSZArray,
        ElementType = symbol is IArrayTypeSymbol array ? TypeRef(array.ElementType) : null,
        PointedAtType = symbol is IPointerTypeSymbol pointer ? TypeRef(pointer.PointedAtType) : null,
        FunctionPointer = symbol is IFunctionPointerTypeSymbol function ? new(TypeRef(function.Signature.ReturnType), function.Signature.RefKind.ToString(),
            function.Signature.CallingConvention.ToString(), function.Signature.UnmanagedCallingConventionTypes.Select(TypeRef).ToArray(),
            function.Signature.Parameters.Select(p => new FunctionPointerParameterDocument(TypeRef(p.Type), p.RefKind.ToString(), p.ScopedKind.ToString())).ToArray()) : null,
        TypeParameter = symbol is ITypeParameterSymbol parameter ? new(parameter.Ordinal, parameter.TypeParameterKind.ToString(),
            (parameter.DeclaringMethod as ISymbol ?? parameter.DeclaringType)?.GetDocumentationCommentId()) : null
    };

    private static string Kind(INamedTypeSymbol type) => type.IsRecord
        ? type.TypeKind == TypeKind.Struct ? "Record structs" : "Records"
        : type.TypeKind switch { TypeKind.Class => "Classes", TypeKind.Struct => "Structs", TypeKind.Interface => "Interfaces", TypeKind.Enum => "Enums", TypeKind.Delegate => "Delegates", _ => "Types" };
    private static string Category(ISymbol symbol) => ExplicitSymbols(symbol).Any() ? "Explicit Interface Implementations" : symbol switch
    {
        IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor } => "Constructors",
        IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator } => "Operators",
        IMethodSymbol { MethodKind: MethodKind.Conversion } => "Conversions",
        IMethodSymbol => "Methods",
        IPropertySymbol { IsIndexer: true } => "Indexers",
        IPropertySymbol => "Properties", IEventSymbol => "Events",
        IFieldSymbol { ContainingType.TypeKind: TypeKind.Enum } => "Enum Members",
        _ => "Fields"
    };

    private IReadOnlyList<SourceDeclaration> Sources(ISymbol symbol)
    {
        var references = DeclarationReferences(symbol);
        return references.Select(r =>
        {
            var node = r.GetSyntax();
            var line = node.GetLocation().GetLineSpan();
            var file = relative(node.SyntaxTree.FilePath);
            var prefix = node.SyntaxTree.GetText().ToString(new Microsoft.CodeAnalysis.Text.TextSpan(0, Math.Min(512, node.SyntaxTree.Length)));
            return new SourceDeclaration(file, line.StartLinePosition.Line + 1,
                file.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase) || prefix.Contains("<auto-generated", StringComparison.OrdinalIgnoreCase));
        }).OrderBy(s => s.File, StringComparer.Ordinal).ThenBy(s => s.Line).ToArray();
    }

    private IReadOnlyList<InheritedMemberDocument> Inherited(INamedTypeSymbol type)
    {
        var result = new List<InheritedMemberDocument>();
        var signatures = new HashSet<string>(StringComparer.Ordinal);
        var overridden = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        static ISymbol? ParentMember(ISymbol member) => member switch
        {
            IMethodSymbol m => m.OverriddenMethod, IPropertySymbol p => p.OverriddenProperty,
            IEventSymbol e => e.OverriddenEvent, _ => null
        };
        foreach (var member in ApiMembers(type))
            for (var parent = ParentMember(member); parent is not null; parent = ParentMember(parent)) overridden.Add(parent.OriginalDefinition);
        string Signature(ISymbol s) => s switch
        {
            IMethodSymbol m => m.MetadataName + "`" + m.Arity + "(" + string.Join(",", m.Parameters.Select(p => p.RefKind + ":" + p.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))) + ")",
            IPropertySymbol p => p.MetadataName + "(" + string.Join(",", p.Parameters.Select(x => x.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat))) + ")",
            _ => s.MetadataName
        };
        foreach (var member in ApiMembers(type)) signatures.Add(Signature(member));
        var bases = new List<INamedTypeSymbol>();
        for (var parent = type.BaseType; parent is not null; parent = parent.BaseType) bases.Add(parent);
        if (type.TypeKind == TypeKind.Interface) bases.AddRange(type.AllInterfaces);
        foreach (var parent in bases)
        {
            foreach (var member in ApiMembers(parent).OrderBy(m => m.MetadataName, StringComparer.Ordinal))
            {
                if (member is IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor or MethodKind.Destructor }) continue;
                if (!unit.Compilation.IsSymbolAccessibleWithin(member, type) || member.DeclaredAccessibility == Accessibility.Private || !policy.VisibleAccessibility(member.DeclaredAccessibility)) continue;
                if (overridden.Contains(member.OriginalDefinition) || !signatures.Add(Signature(member))) continue;
                result.Add(new(parent.ToDisplayString(TypeDisplay), Resolve(parent), member.ToDisplayString(InheritedDisplay), Resolve(member), Category(member)));
            }
        }
        return result;
    }
}
