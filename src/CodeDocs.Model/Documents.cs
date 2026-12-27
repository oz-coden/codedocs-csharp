using System.Security.Cryptography;
using System.Text;

namespace CodeDocs.Model;

/// <summary>Success is complete, Partial contains compiler errors, Fatal indicates that no usable snapshot could be loaded.</summary>
public enum AnalysisState { Success, Partial, Fatal }
/// <summary>Public selects public declarations. Api also includes protected API. NonPrivate includes internal declarations. All includes private declarations.</summary>
public enum Visibility { Public, Api, NonPrivate, All }
/// <summary>KeepExisting and Fail prevent publication after compilation errors. Overwrite permits partial snapshots.</summary>
public enum IncompletePolicy { KeepExisting, Overwrite, Fail }

/// <summary>One segment of a declaration with an optional link to a visible symbol.</summary>
public sealed record TextPart(string Text, string? TargetId = null);
/// <summary>A type occurrence with display text, nullability, nested components and its resolved target where available.</summary>
public sealed record TypeReference(string Display, string? TargetId, string Kind,
    IReadOnlyList<TypeReference> Arguments, string NullableAnnotation = "None")
{
    /// <summary>Simple compiler name without the enclosing namespace.</summary>
    public string Name { get; init; } = "";
    /// <summary>Namespace-qualified C# name for disambiguating search terms.</summary>
    public string QualifiedName { get; init; } = "";
    /// <summary>Name in assembly metadata, including generic arity where applicable.</summary>
    public string MetadataName { get; init; } = "";
    /// <summary>Containing namespace, or an empty string for the global namespace.</summary>
    public string Namespace { get; init; } = "";
    /// <summary>Identity of the defining assembly if the compiler resolved it.</summary>
    public string? AssemblyIdentity { get; init; }
    /// <summary>True for a known value type or a value-constrained type parameter.</summary>
    public bool IsValueType { get; init; }
    /// <summary>True for a known reference type or a reference-constrained type parameter.</summary>
    public bool IsReferenceType { get; init; }
    /// <summary>True for a native integer such as nint.</summary>
    public bool IsNativeInteger { get; init; }
    /// <summary>True for an open generic reference with omitted arguments.</summary>
    public bool IsUnboundGenericType { get; init; }
    /// <summary>Enclosing type of a nested reference, including its type arguments.</summary>
    public TypeReference? ContainingType { get; init; }
    /// <summary>Components in tuple order, preserving explicitly written names.</summary>
    public IReadOnlyList<TupleElementDocument> TupleElements { get; init; } = [];
    /// <summary>Dimension count, or null for a non-array type.</summary>
    public int? ArrayRank { get; init; }
    /// <summary>Identifies a single-dimensional zero-based array when applicable.</summary>
    public bool? IsSZArray { get; init; }
    /// <summary>Array element type, with nested arrays represented recursively.</summary>
    public TypeReference? ElementType { get; init; }
    /// <summary>Target of a pointer declaration.</summary>
    public TypeReference? PointedAtType { get; init; }
    /// <summary>Signature of a function pointer when applicable.</summary>
    public FunctionPointerDocument? FunctionPointer { get; init; }
    /// <summary>Owner and ordinal of a type parameter reference.</summary>
    public TypeParameterReference? TypeParameter { get; init; }
}
/// <summary>A tuple component, including whether the name was written explicitly.</summary>
public sealed record TupleElementDocument(string Name, bool IsExplicitlyNamed, TypeReference Type);
/// <summary>Identity of a type parameter relative to its declaring symbol.</summary>
public sealed record TypeParameterReference(int Ordinal, string Kind, string? DeclaringDocumentationId);
/// <summary>Type and passing mode of a function pointer argument.</summary>
public sealed record FunctionPointerParameterDocument(TypeReference Type, string RefKind, string ScopedKind);
/// <summary>Function pointer signature with calling convention and parameter types.</summary>
public sealed record FunctionPointerDocument(TypeReference ReturnType, string ReturnRefKind, string CallingConvention,
    IReadOnlyList<TypeReference> UnmanagedCallingConventionTypes, IReadOnlyList<FunctionPointerParameterDocument> Parameters);
/// <summary>Typed literal, enum, type reference or array used by a declaration.</summary>
public sealed record ConstantDocument(string Kind, TypeReference? Type, string Display)
{
    /// <summary>Distinguishes an explicit null constant from a missing scalar value.</summary>
    public bool IsNull { get; init; }
    /// <summary>Scalar payload. Enum constants retain their underlying value.</summary>
    public object? Value { get; init; }
    /// <summary>Type represented by a typeof expression.</summary>
    public TypeReference? ReferencedType { get; init; }
    /// <summary>Array constant elements in source order.</summary>
    public IReadOnlyList<ConstantDocument> Elements { get; init; } = [];
}
/// <summary>A generic constraint with linkable display parts.</summary>
public sealed record GenericConstraintDocument(string Kind, string Display, TypeReference? Type, IReadOnlyList<TextPart> Declaration);
/// <summary>One structured XML documentation node and any resolved reference.</summary>
public sealed record DocumentationNode(string Kind, string? Name, string? Text,
    IReadOnlyDictionary<string, string> Attributes, IReadOnlyList<DocumentationNode> Children, string? ReferenceId = null);
/// <summary>Origin, optional XPath and resolution outcome for inherited documentation.</summary>
public sealed record DocumentationInheritance(string? TargetId, string? DocumentationId, string? Path, string Status);
/// <summary>Relative declaration location and whether its file was generated.</summary>
public sealed record SourceDeclaration(string File, int Line, bool Generated);
/// <summary>Attribute target, type, constructor arguments and named arguments.</summary>
public sealed record AttributeDocument(string Display, TypeReference? Type, string Target,
    IReadOnlyList<string> ConstructorArguments, IReadOnlyDictionary<string, string> NamedArguments)
{
    /// <summary>Resolved attribute constructor ID when included in the snapshot.</summary>
    public string? ConstructorId { get; init; }
    /// <summary>Typed positional attribute arguments.</summary>
    public IReadOnlyList<ConstantDocument> ConstructorValues { get; init; } = [];
    /// <summary>Typed attribute arguments keyed by member name.</summary>
    public IReadOnlyDictionary<string, ConstantDocument> NamedValues { get; init; } = new SortedDictionary<string, ConstantDocument>(StringComparer.Ordinal);
}
/// <summary>A generic parameter with variance, constraints and attributes.</summary>
public sealed record GenericParameterDocument(string Name, string Variance, IReadOnlyList<TextPart> Constraints,
    IReadOnlyList<string> ConstraintItems, IReadOnlyList<AttributeDocument> Attributes)
{
    /// <summary>Structured constraints with resolved type references.</summary>
    public IReadOnlyList<GenericConstraintDocument> ConstraintDetails { get; init; } = [];
}
/// <summary>A property or event accessor with its own visibility and modifiers.</summary>
public sealed record AccessorDocument(string Kind, string Accessibility, IReadOnlyList<AttributeDocument> Attributes, IReadOnlyList<string> Modifiers)
{
    /// <summary>Parameters in declaration order with passing modes and defaults.</summary>
    public IReadOnlyList<ParameterDocument> Parameters { get; init; } = [];
}
/// <summary>A method or indexer parameter with its type, passing mode, optional value and attributes.</summary>
public sealed record ParameterDocument(string Name, TypeReference Type, string RefKind, string ScopedKind,
    bool IsParams, bool IsOptional, string? DefaultValue, IReadOnlyList<AttributeDocument> Attributes)
{
    /// <summary>Typed default constant when an explicit value is available.</summary>
    public ConstantDocument? Default { get; init; }
}
/// <summary>A type reference in the declared API, classified by its role.</summary>
public sealed record Relationship(string Kind, TypeReference Type, string? MemberId = null);
/// <summary>Original and resolved XML documentation, structured sections and reference mappings.</summary>
public sealed record DocumentationComment(string RawXml, string Xml, IReadOnlyDictionary<string, string> References,
    string? InheritedFrom = null)
{
    /// <summary>Structured XML elements from the resolved documentation.</summary>
    public IReadOnlyList<DocumentationNode> Sections { get; init; } = [];
    /// <summary>Sources and outcomes of inheritdoc resolution.</summary>
    public IReadOnlyList<DocumentationInheritance> Inheritances { get; init; } = [];
}
/// <summary>A compiler, workspace or documentation diagnostic with optional location.</summary>
public sealed record DiagnosticDocument(string Severity, string Code, string Message, string? File = null, int? Line = null);
/// <summary>A visible inherited declaration with links to the owning type and member when available.</summary>
public sealed record InheritedMemberDocument(string DeclaringType, string? TypeId, string Name, string? MemberId, string Category);

/// <summary>Facts shared by type and member declarations in the selected compilation.</summary>
public abstract record SymbolDocument
{
    /// <summary>Project-scoped identifier that distinguishes overloads. Use this value for exact lookups.</summary>
    public required string Id { get; init; }
    /// <summary>Compiler XML documentation ID, when available.</summary>
    public required string DocumentationId { get; init; }
    /// <summary>Compiler name. Constructors and operators may have metadata names.</summary>
    public required string Name { get; init; }
    /// <summary>Declared access modifier before containment and visibility filtering.</summary>
    public required string Accessibility { get; init; }
    /// <summary>Ordered linkable pieces of the displayed C# declaration.</summary>
    public required IReadOnlyList<TextPart> Declaration { get; init; }
    /// <summary>Modifiers in deterministic display order.</summary>
    public required IReadOnlyList<string> Modifiers { get; init; }
    /// <summary>All known declaration sites, including partial files.</summary>
    public required IReadOnlyList<SourceDeclaration> Declarations { get; init; }
    /// <summary>Attributes on the symbol and any associated backing field.</summary>
    public required IReadOnlyList<AttributeDocument> Attributes { get; init; }
    /// <summary>XML comments and their resolution metadata. Missing descriptions remain empty.</summary>
    public required DocumentationComment Documentation { get; init; }
    /// <summary>Type parameters in declaration order.</summary>
    public required IReadOnlyList<GenericParameterDocument> GenericParameters { get; init; }
    /// <summary>Typed references from the declaration, excluding method-body calls.</summary>
    public required IReadOnlyList<Relationship> Relationships { get; init; }
    /// <summary>Compiler-synthesized declaration. This is independent of whether its source file is generated.</summary>
    public bool IsImplicitlyDeclared { get; init; }
    /// <summary>Stable HTML and Markdown fragment derived from Id.</summary>
    public string Anchor => StableId.Anchor(Id);
}

/// <summary>A single member or overload and its signature, modifiers and parameter metadata.</summary>
public sealed record MemberDocument : SymbolDocument
{
    /// <summary>Member group before search-specific classification of constants and extensions.</summary>
    public required string Category { get; init; }
    /// <summary>Return or declared value type when the symbol has one.</summary>
    public TypeReference? ValueType { get; init; }
    /// <summary>Parameters in declaration order with passing modes and defaults.</summary>
    public IReadOnlyList<ParameterDocument> Parameters { get; init; } = [];
    /// <summary>Interface contracts implemented explicitly, with internal IDs when possible.</summary>
    public IReadOnlyList<string> ExplicitImplementations { get; init; } = [];
    /// <summary>Display forms of property accessors, including differing access levels.</summary>
    public IReadOnlyList<string> Accessors { get; init; } = [];
    /// <summary>Property or event accessors with their own metadata.</summary>
    public IReadOnlyList<AccessorDocument> AccessorDetails { get; init; } = [];
    /// <summary>Display spelling of a field or enum constant.</summary>
    public string? ConstantValue { get; init; }
    /// <summary>Structured field or enum value.</summary>
    public ConstantDocument? Constant { get; init; }
    /// <summary>Passing mode for a method or property result.</summary>
    public string? ReturnRefKind { get; init; }
    /// <summary>True when the compiler recognizes an extension method.</summary>
    public bool IsExtensionMethod { get; init; }
    /// <summary>Receiver type of an extension method.</summary>
    public TypeReference? ExtensionTarget { get; init; }
    /// <summary>True for a constructor introduced by the type declaration.</summary>
    public bool IsPrimaryConstructor { get; init; }
}

/// <summary>A visible type with merged partial declarations and separate inherited members.</summary>
public sealed record TypeDocument : SymbolDocument
{
    /// <summary>Containing namespace, or an empty string for the global namespace.</summary>
    public required string Namespace { get; init; }
    /// <summary>Key of the project that contributed the type.</summary>
    public required string ProjectId { get; init; }
    /// <summary>Type category used for grouping within a namespace.</summary>
    public required string Kind { get; init; }
    /// <summary>ID of a visible enclosing type, or null at the top level.</summary>
    public string? ContainingTypeId { get; init; }
    /// <summary>Direct base type, including external bases that have no link.</summary>
    public TypeReference? BaseType { get; init; }
    /// <summary>Directly declared interfaces with generic arguments.</summary>
    public IReadOnlyList<TypeReference> Interfaces { get; init; } = [];
    /// <summary>Selected declarations on the merged type in stable ID order.</summary>
    public IReadOnlyList<MemberDocument> Members { get; init; } = [];
    /// <summary>Members accessible from bases after suppressing overrides.</summary>
    public IReadOnlyList<InheritedMemberDocument> InheritedMembers { get; init; } = [];
    /// <summary>Invoke signature when this declaration is a delegate.</summary>
    public MemberDocument? DelegateSignature { get; init; }
}

/// <summary>A namespace across projects and its visible type IDs.</summary>
public sealed record NamespaceDocument(string Name, IReadOnlyList<string> TypeIds);
/// <summary>Build metadata, assembly attributes and type IDs for one loaded project.</summary>
public sealed record ProjectDocument(string Id, string Name, string File, string AssemblyName,
    string? TargetFramework, string LanguageVersion, string NullableContext,
    IReadOnlyList<string> PreprocessorSymbols, IReadOnlyList<string> References,
    IReadOnlyList<AttributeDocument> Attributes, IReadOnlyList<string> TypeIds)
{
    /// <summary>Resolved internal project references, scoped to this workspace.</summary>
    public IReadOnlyList<string> ReferencedProjectIds { get; init; } = [];
    /// <summary>Version of the compiled assembly.</summary>
    public string? AssemblyVersion { get; init; }
}
/// <summary>A snapshot of a selected compilation. Check State and Diagnostics before publishing.</summary>
public sealed record SolutionDocument(string Name, string Input, string ToolVersion, AnalysisState State,
    IReadOnlyList<ProjectDocument> Projects, IReadOnlyList<NamespaceDocument> Namespaces,
    IReadOnlyList<TypeDocument> Types, IReadOnlyList<DiagnosticDocument> Diagnostics)
{
    /// <summary>Visibility used for analysis, when recorded by the producer.</summary>
    public Visibility? Visibility { get; init; }
    /// <summary>Explicit MSBuild framework selection, or null for the workspace default.</summary>
    public string? Framework { get; init; }
    /// <summary>Explicit MSBuild configuration, or null for the workspace default.</summary>
    public string? Configuration { get; init; }
}

/// <summary>Maps stable symbol identities to paths and anchors independent of display names.</summary>
public static class StableId
{
    /// <summary>Returns the lowercase hexadecimal anchor for a full symbol ID.</summary>
    public static string Anchor(string id) => "s-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id))).ToLowerInvariant();
    /// <summary>Returns the HTML filename for a type ID.</summary>
    public static string TypeFile(string id) => Anchor(id) + ".html";
}
