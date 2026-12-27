using System.Collections.Immutable;
using System.Globalization;
using CodeDocs.Model;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CodeDocs.Analysis;

/// <summary>Projects Roslyn compilations into a shared documentation model using the requested visibility.</summary>
public sealed class SymbolAnalyzer(IReadOnlyList<CompilationUnit> units, string root, Visibility visibility)
{
    /// <summary>Builds a fresh symbol index and returns a deterministic snapshot. Ambiguous IDs are diagnosed and omitted.</summary>
    public SolutionDocument Analyze(string input, IEnumerable<DiagnosticDocument>? initialDiagnostics = null) =>
        new AnalysisSession(units, root, visibility).Analyze(input, initialDiagnostics);
}

internal sealed class AnalysisSession
{
    private readonly IReadOnlyList<CompilationUnit> units;
    private readonly string root;
    private readonly VisibilityPolicy policy;
    private readonly Visibility visibilityMode;
    private readonly SymbolIndex index;
    private readonly List<DiagnosticDocument> diagnostics = [];
    private CompilationUnit current = null!;
    private string projectId = "";
    private AttributeReader attributes = null!;
    private static readonly SymbolDisplayFormat Display = DeclarationFormat(SymbolDisplayTypeQualificationStyle.NameAndContainingTypes);
    private static readonly SymbolDisplayFormat QualifiedDisplay = DeclarationFormat(SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);
    private static SymbolDisplayFormat DeclarationFormat(SymbolDisplayTypeQualificationStyle style) => new(
        typeQualificationStyle: style,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters | SymbolDisplayGenericsOptions.IncludeVariance | SymbolDisplayGenericsOptions.IncludeTypeConstraints,
        memberOptions: SymbolDisplayMemberOptions.IncludeAccessibility | SymbolDisplayMemberOptions.IncludeModifiers |
            SymbolDisplayMemberOptions.IncludeType | SymbolDisplayMemberOptions.IncludeParameters | SymbolDisplayMemberOptions.IncludeExplicitInterface |
            SymbolDisplayMemberOptions.IncludeRef | SymbolDisplayMemberOptions.IncludeConstantValue,
        parameterOptions: SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeName |
            SymbolDisplayParameterOptions.IncludeDefaultValue | SymbolDisplayParameterOptions.IncludeParamsRefOut | SymbolDisplayParameterOptions.IncludeExtensionThis,
        propertyStyle: SymbolDisplayPropertyStyle.ShowReadWriteDescriptor,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers |
            SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
    private static readonly SymbolDisplayFormat TypeDisplay = Display.WithGenericsOptions(
        SymbolDisplayGenericsOptions.IncludeTypeParameters | SymbolDisplayGenericsOptions.IncludeVariance);

    private static readonly SymbolDisplayFormat QualifiedType = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers |
            SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    internal AnalysisSession(IReadOnlyList<CompilationUnit> units, string root, Visibility visibility)
    {
        this.units = units;
        this.root = root;
        visibilityMode = visibility;
        policy = new(visibility);
        index = new(diagnostics);
    }

    public SolutionDocument Analyze(string input, IEnumerable<DiagnosticDocument>? initialDiagnostics = null)
    {
        if (initialDiagnostics is not null) diagnostics.AddRange(initialDiagnostics);
        foreach (var unit in units)
        {
            current = unit; projectId = ProjectId(unit);
            foreach (var type in Types(unit.Compilation.Assembly.GlobalNamespace))
            {
                if (!policy.Visible(type)) continue;
                Register(type);
                foreach (var member in ApiMembers(type).Where(policy.Visible)) Register(member);
            }
        }
        var projects = new List<ProjectDocument>();
        var types = new List<TypeDocument>();
        foreach (var unit in units)
        {
            current = unit; projectId = ProjectId(unit);
            attributes = new AttributeReader(unit.Compilation, TypeRef, Resolve);
            foreach (var diagnostic in unit.Compilation.GetDiagnostics().Where(d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning))
            {
                var span = diagnostic.Location.GetLineSpan();
                diagnostics.Add(new(diagnostic.Severity.ToString(), diagnostic.Id, diagnostic.GetMessage(CultureInfo.InvariantCulture),
                    diagnostic.Location.IsInSource ? Relative(span.Path) : null,
                    diagnostic.Location.IsInSource ? span.StartLinePosition.Line + 1 : null));
            }
            var projectTypes = Unambiguous(Types(unit.Compilation.Assembly.GlobalNamespace).Where(policy.Visible)).Select(BuildType).OrderBy(t => t.Id, StringComparer.Ordinal).ToArray();
            types.AddRange(projectTypes);
            var parse = unit.Compilation.SyntaxTrees.FirstOrDefault()?.Options as CSharpParseOptions;
            projects.Add(new(projectId, unit.Name, unit.File, unit.Compilation.AssemblyName ?? unit.Name,
                TargetFramework(unit.Compilation), parse?.LanguageVersion.ToString() ?? "Default",
                (unit.Compilation.Options as CSharpCompilationOptions)?.NullableContextOptions.ToString() ?? "Unknown",
                parse?.PreprocessorSymbolNames.Order(StringComparer.Ordinal).ToArray() ?? [],
                unit.Compilation.References.Select(r => r.Display is null ? "<compilation>" : Path.GetFileName(r.Display)).Order(StringComparer.Ordinal).ToArray(),
                Attributes(unit.Compilation.Assembly), projectTypes.Select(t => t.Id).ToArray())
            {
                AssemblyVersion = unit.Compilation.Assembly.Identity.Version.ToString(),
                ReferencedProjectIds = unit.Compilation.References.OfType<CompilationReference>()
                    .SelectMany(r => units.Where(u => ReferenceEquals(u.Compilation, r.Compilation)))
                    .Select(ProjectId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()
            });
        }
        var orderedTypes = types.OrderBy(t => t.Id, StringComparer.Ordinal).ToArray();
        var orderedDiagnostics = diagnostics.Select(d => d with { Message = d.Message.Replace(root + Path.DirectorySeparatorChar, "", StringComparison.Ordinal) }).Distinct().OrderBy(d => d.File, StringComparer.Ordinal).ThenBy(d => d.Line).ThenBy(d => d.Code, StringComparer.Ordinal).ThenBy(d => d.Message, StringComparer.Ordinal).ToArray();
        return new(Path.GetFileNameWithoutExtension(input), Path.GetFileName(input), ProductInfo.Version,
            orderedDiagnostics.Any(d => d.Severity == "Error") ? AnalysisState.Partial : AnalysisState.Success,
            projects.OrderBy(p => p.Id, StringComparer.Ordinal).ToArray(),
            orderedTypes.GroupBy(t => t.Namespace).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new NamespaceDocument(g.Key, g.Select(t => t.Id).ToArray())).ToArray(),
            orderedTypes, orderedDiagnostics) { Visibility = visibilityMode };
    }

    private static string? TargetFramework(Compilation compilation) => compilation.Assembly.GetAttributes()
        .FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "System.Runtime.Versioning.TargetFrameworkAttribute")?.ConstructorArguments.FirstOrDefault().Value as string;
    private static string ProjectId(CompilationUnit unit) => unit.File + "|" + unit.Name;
    private string Id(ISymbol symbol) => projectId + "::" + (symbol.GetDocumentationCommentId() ?? symbol.Kind + ":" + symbol.ToDisplayString());
    private void Register(ISymbol symbol) => index.Register(current.Compilation, symbol, Id(symbol));
    private string? Resolve(ISymbol? symbol) => index.Resolve(current.Compilation, symbol);

    private string Relative(string path) => string.IsNullOrEmpty(path) ? "<generated>" : (Path.IsPathRooted(path) ? Path.GetRelativePath(root, path) : path).Replace('\\', '/');
    private static IEnumerable<INamedTypeSymbol> Types(INamespaceSymbol ns)
    {
        foreach (var child in ns.GetNamespaceMembers().OrderBy(n => n.Name, StringComparer.Ordinal))
            foreach (var type in Types(child)) yield return type;
        foreach (var type in ns.GetTypeMembers().OrderBy(t => t.MetadataName, StringComparer.Ordinal))
            foreach (var nested in SelfAndNested(type)) yield return nested;
    }
    private static IEnumerable<INamedTypeSymbol> SelfAndNested(INamedTypeSymbol type)
    {
        if (type.IsExtension) yield break;
        yield return type;
        foreach (var nested in type.GetTypeMembers().OrderBy(t => t.MetadataName, StringComparer.Ordinal))
            foreach (var child in SelfAndNested(nested)) yield return child;
    }
    private static IEnumerable<ISymbol> ApiMembers(INamedTypeSymbol type) => ExtensionBlocks.MembersOf(type).Where(m => m switch
    {
        INamedTypeSymbol => false,
        IMethodSymbol method => method.PartialDefinitionPart is null && method.MethodKind is MethodKind.Ordinary or MethodKind.Constructor or MethodKind.StaticConstructor or MethodKind.Destructor or MethodKind.UserDefinedOperator or MethodKind.Conversion or MethodKind.ExplicitInterfaceImplementation,
        IFieldSymbol field => field.AssociatedSymbol is null && field.Name != "value__",
        IPropertySymbol property => property.PartialDefinitionPart is null,
        IEventSymbol @event => @event.PartialDefinitionPart is null,
        _ => false
    });

    private static string AccessibilityText(ISymbol symbol) => symbol is INamedTypeSymbol { IsFileLocal: true } ? "file" : symbol.DeclaredAccessibility switch
    {
        Accessibility.Public => "public", Accessibility.Private => "private", Accessibility.Internal => "internal",
        Accessibility.Protected => "protected", Accessibility.ProtectedOrInternal => "protected internal",
        Accessibility.ProtectedAndInternal => "private protected", _ => ""
    };

    private IReadOnlyList<TextPart> Parts(ISymbol symbol, bool typeOnly = false, bool qualify = false) =>
        symbol.ToDisplayParts(qualify ? QualifiedDisplay : typeOnly ? TypeDisplay : Display)
        .Select(p => new TextPart(p.ToString(), Resolve(p.Symbol))).ToArray();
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
    private static string Category(ISymbol symbol) => VisibilityPolicy.ExplicitSymbols(symbol).Any() ? "Explicit Interface Implementations" : symbol switch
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
        var visible = Unambiguous(ApiMembers(type).Where(policy.Visible)).ToArray();
        var qualify = OverloadNames.Collisions(visible);
        var members = visible.Select(m => BuildMember(m, qualify.Contains(m))).OrderBy(m => m.Id, StringComparer.Ordinal).ToArray();
        var relationships = new List<Relationship>();
        if (type.BaseType is not null) relationships.Add(new("BaseType", TypeRef(type.BaseType)));
        relationships.AddRange(type.Interfaces.Select(t => new Relationship("Interface", TypeRef(t))));
        if (type.DelegateInvokeMethod is { } invoke)
        {
            relationships.Add(new("ReturnType", TypeRef(invoke.ReturnType)));
            relationships.AddRange(invoke.Parameters.Select(p => new Relationship("Parameter", TypeRef(p.Type))));
        }
        relationships.AddRange(type.TypeParameters.SelectMany(p => p.ConstraintTypes).Select(t => new Relationship("GenericConstraint", TypeRef(t))));
        relationships.AddRange(type.GetAttributes().Where(a => a.AttributeClass is not null).Select(a => new Relationship("Attribute", TypeRef(a.AttributeClass!))));
        relationships.AddRange(AttributeRelationships(Attributes(type), null));
        return new()
        {
            Id = Id(type), DocumentationId = type.GetDocumentationCommentId() ?? "", Name = type.ToDisplayString(TypeDisplay),
            Namespace = type.ContainingNamespace.IsGlobalNamespace ? "" : type.ContainingNamespace.ToDisplayString(), ProjectId = projectId,
            Accessibility = AccessibilityText(type), Declaration = TypeDeclaration(type), Kind = Kind(type),
            Modifiers = Modifiers(type), Declarations = Sources(type), Attributes = Attributes(type), Documentation = Documentation(type),
            GenericParameters = Generics(type.TypeParameters), Relationships = relationships,
            IsImplicitlyDeclared = type.IsImplicitlyDeclared, ContainingTypeId = Resolve(type.ContainingType),
            BaseType = type.BaseType is null ? null : TypeRef(type.BaseType), Interfaces = type.Interfaces.Select(TypeRef).ToArray(),
            Members = members, InheritedMembers = Inherited(type),
            DelegateSignature = type.DelegateInvokeMethod is null ? null : BuildMember(type.DelegateInvokeMethod)
        };
    }

    private IReadOnlyList<TextPart> TypeDeclaration(INamedTypeSymbol type)
    {
        if (type.TypeKind == TypeKind.Delegate) return type.ToDisplayParts(new SymbolDisplayFormat(typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes, genericsOptions: Display.GenericsOptions, memberOptions: Display.MemberOptions, parameterOptions: Display.ParameterOptions, delegateStyle: SymbolDisplayDelegateStyle.NameAndSignature, kindOptions: SymbolDisplayKindOptions.IncludeTypeKeyword, miscellaneousOptions: Display.MiscellaneousOptions)).Select(p => new TextPart(p.ToString(), Resolve(p.Symbol))).ToArray();
        var parts = new List<TextPart>();
        var modifiers = Modifiers(type).Where(m => m is not ("public" or "private" or "internal" or "protected" or "file"));
        var prefix = string.Join(" ", new[] { AccessibilityText(type) }.Concat(modifiers).Where(m => m.Length > 0));
        var keyword = type.IsRecord ? (type.TypeKind == TypeKind.Struct ? "record struct" : "record") : type.TypeKind.ToString().ToLowerInvariant();
        parts.Add(new(prefix + (prefix.Length > 0 ? " " : "") + keyword + " "));
        parts.Add(new(Escape(type.Name), Resolve(type)));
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
        foreach (var generic in Generics(type.TypeParameters).Where(g => g.ConstraintItems.Count > 0))
        {
            parts.Add(new("\n    where " + generic.Name + " : "));
            parts.AddRange(generic.Constraints);
        }
        return parts;
    }

    private MemberDocument BuildMember(ISymbol symbol, bool qualify = false)
    {
        var method = symbol as IMethodSymbol;
        var property = symbol as IPropertySymbol;
        var block = symbol.ContainingType is { IsExtension: true } extension ? extension : null;
        var receiver = block?.ExtensionParameter;
        var blockParameters = block?.TypeParameters ?? [];
        var methodParameters = method?.TypeParameters ?? [];
        var typeParameters = blockParameters.AddRange(methodParameters);
        var parameters = method?.Parameters ?? property?.Parameters ?? [];
        var valueType = symbol switch { IMethodSymbol m => m.ReturnType, IPropertySymbol p => p.Type, IFieldSymbol f => f.Type, IEventSymbol e => e.Type, _ => null };
        var relationships = parameters.Select(p => new Relationship(method?.MethodKind == MethodKind.Constructor ? "ConstructorParameter" : "Parameter", TypeRef(p.Type), Id(symbol))).ToList();
        if (valueType is not null) relationships.Add(new(symbol is IMethodSymbol ? "ReturnType" : symbol.Kind + "Type", TypeRef(valueType), Id(symbol)));
        relationships.AddRange(typeParameters.SelectMany(p => p.ConstraintTypes).Select(t => new Relationship("GenericConstraint", TypeRef(t), Id(symbol))));
        relationships.AddRange(symbol.GetAttributes().Where(a => a.AttributeClass is not null).Select(a => new Relationship("Attribute", TypeRef(a.AttributeClass!), Id(symbol))));
        relationships.AddRange(AttributeRelationships(Attributes(symbol)
            .Concat(parameters.SelectMany(p => Attributes(p)))
            .Concat(typeParameters.SelectMany(p => Attributes(p)))
            .Concat(receiver == null ? [] : Attributes(receiver))
            .Concat(AccessorSymbols(symbol).SelectMany(a => Attributes(a).Concat(a.Parameters.SelectMany(p => Attributes(p))))), Id(symbol)));
        var declaration = Parts(symbol, qualify: qualify).ToList();
        var modifiers = Modifiers(symbol);
        string[] prefixModifiers = ["public", "protected", "internal", "private", "file", "new", "static", "abstract", "virtual", "sealed", "override", "readonly", "extern", "required", "volatile", "const"];
        var insertion = 0;
        while (insertion < declaration.Count && (string.IsNullOrWhiteSpace(declaration[insertion].Text) || prefixModifiers.Contains(declaration[insertion].Text))) insertion++;
        foreach (var modifier in modifiers.Where(m => m is "async" or "unsafe" or "partial" or "scoped"))
            if (!declaration.Any(p => p.Text == modifier)) declaration.Insert(insertion++, new(modifier + " "));
        if (property is not null)
        {
            var text = string.Concat(declaration.Select(p => p.Text));
            var start = text.IndexOf(" {", StringComparison.Ordinal);
            if (start >= 0)
            {
                var length = 0;
                declaration = declaration.TakeWhile(p => { var keep = length < start; length += p.Text.Length; return keep; }).ToList();
            }
            declaration.Add(new(" { " + string.Join(" ", Accessors(property)) + " }"));
        }
        var blockGenerics = Generics(blockParameters);
        if (receiver != null)
        {
            ExtensionBlocks.Wrap(declaration, string.IsNullOrEmpty(receiver.Name)
                ? Parts(receiver.Type, true, qualify) : Parts(receiver, qualify: qualify), blockGenerics);
        }
        return new()
        {
            Id = Id(symbol), DocumentationId = symbol.GetDocumentationCommentId() ?? "", Name = symbol.Name,
            Accessibility = AccessibilityText(symbol), Declaration = declaration, Category = Category(symbol), Modifiers = modifiers,
            Declarations = Sources(symbol), Attributes = Attributes(symbol), Documentation = Documentation(symbol),
            ExtensionTypeParameters = blockGenerics, GenericParameters = Generics(methodParameters), Relationships = relationships, IsImplicitlyDeclared = symbol.IsImplicitlyDeclared,
            ValueType = valueType is null ? null : TypeRef(valueType), Parameters = parameters.Select(Parameter).ToArray(),
            ExplicitImplementations = VisibilityPolicy.ExplicitSymbols(symbol).Select(s => Resolve(s) ?? s.GetDocumentationCommentId() ?? s.ToDisplayString()).ToArray(),
            Accessors = property is null ? [] : Accessors(property),
            AccessorDetails = AccessorSymbols(symbol).Select(a => new AccessorDocument(a.MethodKind.ToString(), AccessibilityText(a), Attributes(a), Modifiers(a)) { Parameters = a.Parameters.Select(Parameter).ToArray() }).ToArray(),
            ConstantValue = symbol is IFieldSymbol { HasConstantValue: true } field ? AttributeReader.Constant(field.ConstantValue) : null,
            Constant = symbol is IFieldSymbol { HasConstantValue: true } constantField ? Value(constantField.Type, constantField.ConstantValue) : null,
            ReturnRefKind = method?.RefKind.ToString() ?? property?.RefKind.ToString(),
            IsExtensionMethod = method is { IsExtensionMethod: true } || (receiver != null && method?.MethodKind == MethodKind.Ordinary),
            ExtensionReceiver = receiver == null ? null : Parameter(receiver),
            ExtensionTarget = receiver != null ? TypeRef(receiver.Type) :
                method is { IsExtensionMethod: true, Parameters.Length: > 0 } ? TypeRef(method.Parameters[0].Type) : null,
            UsesQualifiedNames = qualify, IsPrimaryConstructor = method is not null && IsPrimary(method)
        };
    }

    private static IEnumerable<IMethodSymbol> AccessorSymbols(ISymbol symbol) => (symbol switch
    {
        IPropertySymbol p => new[] { p.GetMethod, p.SetMethod },
        IEventSymbol e => new[] { e.AddMethod, e.RemoveMethod, e.RaiseMethod },
        _ => Array.Empty<IMethodSymbol?>()
    }).OfType<IMethodSymbol>();
    private static IReadOnlyList<string> Accessors(IPropertySymbol property) => new[] { property.GetMethod, property.SetMethod }.Where(m => m is not null).Select(m =>
        (m!.DeclaredAccessibility != property.DeclaredAccessibility ? AccessibilityText(m) + " " : "") +
        (m.MethodKind == MethodKind.PropertyGet ? "get;" : m.IsInitOnly ? "init;" : "set;")).ToArray();
    private ParameterDocument Parameter(IParameterSymbol p) => new(p.Name, TypeRef(p.Type), p.RefKind.ToString(), p.ScopedKind.ToString(),
        p.IsParams, p.IsOptional, p.HasExplicitDefaultValue ? AttributeReader.Constant(p.ExplicitDefaultValue) : null, Attributes(p))
    { Default = p.HasExplicitDefaultValue ? Value(p.Type, p.ExplicitDefaultValue) : null };
    private static bool IsPrimary(IMethodSymbol method) => method.MethodKind == MethodKind.Constructor && method.DeclaringSyntaxReferences.Any(r => r.GetSyntax() is TypeDeclarationSyntax { ParameterList: not null });
    private static string Escape(string name) => SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ? "@" + name : name;


    private IReadOnlyList<string> Modifiers(ISymbol symbol)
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

    private IReadOnlyList<GenericParameterDocument> Generics(ImmutableArray<ITypeParameterSymbol> parameters) => parameters.Select(p =>
    {
        var details = new List<GenericConstraintDocument>();
        void Keyword(string kind, string text) => details.Add(new(kind, text, null, [new(text)]));
        if (p.HasUnmanagedTypeConstraint) Keyword("Unmanaged", "unmanaged");
        else if (p.HasValueTypeConstraint) Keyword("ValueType", "struct");
        else if (p.HasReferenceTypeConstraint) Keyword("ReferenceType", p.ReferenceTypeConstraintNullableAnnotation == NullableAnnotation.Annotated ? "class?" : "class");
        if (p.HasNotNullConstraint) Keyword("NotNull", "notnull");
        details.AddRange(p.ConstraintTypes.Select(t => new GenericConstraintDocument("Type", t.ToDisplayString(TypeDisplay), TypeRef(t), Parts(t, true))));
        if (p.HasConstructorConstraint) Keyword("Constructor", "new()");
        if (p.AllowsRefLikeType) Keyword("AllowsRefLikeType", "allows ref struct");
        var parts = new List<TextPart>();
        foreach (var item in details) { if (parts.Count > 0) parts.Add(new(", ")); parts.AddRange(item.Declaration); }
        return new GenericParameterDocument(p.Name, p.Variance.ToString(), parts, details.Select(i => i.Display).ToArray(), Attributes(p))
        { ConstraintDetails = details };
    }).ToArray();

    private IReadOnlyList<AttributeDocument> Attributes(ISymbol symbol) => attributes.Read(symbol);
    private ConstantDocument Value(ITypeSymbol? type, object? value) => attributes.Value(type, value);

    private static IEnumerable<Relationship> AttributeRelationships(IEnumerable<AttributeDocument> attributes, string? memberId)
    {
        foreach (var attribute in attributes)
        {
            if (attribute.Type is not null) yield return new("Attribute", attribute.Type, memberId);
            foreach (var value in attribute.ConstructorValues.Concat(attribute.NamedValues.Values).SelectMany(ConstantTypes))
                yield return new("AttributeArgument", value, memberId);
        }
    }
    private static IEnumerable<TypeReference> ConstantTypes(ConstantDocument constant)
    {
        if (constant.Type is not null) yield return constant.Type;
        if (constant.ReferencedType is not null) yield return constant.ReferencedType;
        foreach (var type in constant.Elements.SelectMany(ConstantTypes)) yield return type;
    }

    private static IEnumerable<SyntaxReference> DeclarationReferences(ISymbol symbol)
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

    private IReadOnlyList<SourceDeclaration> Sources(ISymbol symbol)
    {
        var references = DeclarationReferences(symbol);
        return references.Select(r =>
        {
            var node = r.GetSyntax();
            var line = node.GetLocation().GetLineSpan();
            var file = Relative(node.SyntaxTree.FilePath);
            var prefix = node.SyntaxTree.GetText().ToString(new Microsoft.CodeAnalysis.Text.TextSpan(0, Math.Min(512, node.SyntaxTree.Length)));
            return new SourceDeclaration(file, line.StartLinePosition.Line + 1,
                file.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".generated.cs", StringComparison.OrdinalIgnoreCase) || prefix.Contains("<auto-generated", StringComparison.OrdinalIgnoreCase));
        }).OrderBy(s => s.File, StringComparer.Ordinal).ThenBy(s => s.Line).ToArray();
    }

    private DocumentationComment Documentation(ISymbol symbol) => new XmlDocumentationReader(current.Compilation, Resolve, diagnostics).Read(symbol);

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
                if (!current.Compilation.IsSymbolAccessibleWithin(member, type) || member.DeclaredAccessibility == Accessibility.Private || !policy.VisibleAccessibility(member.DeclaredAccessibility)) continue;
                if (overridden.Contains(member.OriginalDefinition) || !signatures.Add(Signature(member))) continue;
                result.Add(new(parent.ToDisplayString(TypeDisplay), Resolve(parent), member.ToDisplayString(Display), Resolve(member), Category(member)));
            }
        }
        return result;
    }
}
