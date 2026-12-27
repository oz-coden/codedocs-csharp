using System.Security.Cryptography;
using System.Text;

namespace CodeDocs.Model;

/// <summary>Success is complete, Partial contains compiler errors, Fatal indicates that no usable snapshot could be loaded.</summary>
public enum AnalysisState
{
    /// <summary>No analysis errors were reported. Warnings may be present.</summary>
    Success,
    /// <summary>Some declarations may be incomplete because of errors.</summary>
    Partial,
    /// <summary>The workspace did not provide a usable snapshot.</summary>
    Fatal,
}
/// <summary>Public selects public declarations. Api also includes protected API. NonPrivate includes internal declarations. All includes private declarations.</summary>
public enum Visibility
{
    /// <summary>Include public declarations in publicly visible types.</summary>
    Public,
    /// <summary>Also include members accessible to external derived types.</summary>
    Api,
    /// <summary>Include internal declarations while excluding private declarations.</summary>
    NonPrivate,
    /// <summary>Include declarations regardless of access level.</summary>
    All,
}
/// <summary>KeepExisting and Fail prevent publication after compilation errors. Overwrite permits partial snapshots.</summary>
public enum IncompletePolicy
{
    /// <summary>Skip replacement and keep the previous output on partial analysis.</summary>
    KeepExisting,
    /// <summary>Allow publication of a partial snapshot with diagnostics.</summary>
    Overwrite,
    /// <summary>Report incomplete analysis as failure without replacing output.</summary>
    Fail,
}

/// <summary>One segment of a declaration with an optional link to a visible symbol.</summary>
/// <param name="Text">Literal text to concatenate in declaration order.</param>
/// <param name="TargetId">Visible declaration ID to link, or null for unlinked text.</param>
public sealed record TextPart(string Text, string? TargetId = null);
/// <summary>A type occurrence with display text, nullability, nested components and its resolved target where available.</summary>
/// <param name="Display">C# spelling for this occurrence, including nullable annotations.</param>
/// <param name="TargetId">ID of the visible type definition, or null for external or unresolved types.</param>
/// <param name="Kind">Roslyn type classification, such as Class, Array or TypeParameter.</param>
/// <param name="Arguments">Type arguments at this level in declaration order.</param>
/// <param name="NullableAnnotation">Compiler nullable annotation for this occurrence.</param>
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
/// <param name="Name">Element name, including a compiler-assigned name when none was written.</param>
/// <param name="IsExplicitlyNamed">True when the declaration explicitly names this element.</param>
/// <param name="Type">Type at this tuple position.</param>
public sealed record TupleElementDocument(string Name, bool IsExplicitlyNamed, TypeReference Type);
/// <summary>Identity of a type parameter relative to its declaring symbol.</summary>
/// <param name="Ordinal">Zero-based position within the declaring type or method.</param>
/// <param name="Kind">Identifies a type parameter of a type or a method.</param>
/// <param name="DeclaringDocumentationId">Compiler documentation ID of the declaring symbol, when available.</param>
public sealed record TypeParameterReference(int Ordinal, string Kind, string? DeclaringDocumentationId);
/// <summary>Type and passing mode of a function pointer argument.</summary>
/// <param name="Type">Type passed at this position.</param>
/// <param name="RefKind">Parameter passing convention, such as Ref or In.</param>
/// <param name="ScopedKind">Compiler classification of the scoped lifetime.</param>
public sealed record FunctionPointerParameterDocument(TypeReference Type, string RefKind, string ScopedKind);
/// <summary>Function pointer signature with calling convention and parameter types.</summary>
/// <param name="ReturnType">Type produced by the pointer invocation.</param>
/// <param name="ReturnRefKind">By-reference convention for the return value.</param>
/// <param name="CallingConvention">Signature calling convention supplied by the compiler.</param>
/// <param name="UnmanagedCallingConventionTypes">Additional unmanaged convention types in signature order.</param>
/// <param name="Parameters">Invocation parameters in declaration order.</param>
public sealed record FunctionPointerDocument(TypeReference ReturnType, string ReturnRefKind, string CallingConvention,
    IReadOnlyList<TypeReference> UnmanagedCallingConventionTypes, IReadOnlyList<FunctionPointerParameterDocument> Parameters);
/// <summary>Typed literal, enum, type reference or array used by a declaration.</summary>
/// <param name="Kind">Constant classification, for example Primitive, Enum or Array.</param>
/// <param name="Type">Declared constant type, when known.</param>
/// <param name="Display">Textual representation for a signature or attribute.</param>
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
/// <param name="Kind">Constraint category, such as Type, Constructor or NotNull.</param>
/// <param name="Display">C# spelling of the constraint without the where clause.</param>
/// <param name="Type">Constrained type for a type constraint, otherwise null.</param>
/// <param name="Declaration">Ordered display fragments with links to visible types.</param>
public sealed record GenericConstraintDocument(string Kind, string Display, TypeReference? Type, IReadOnlyList<TextPart> Declaration);
/// <summary>One structured XML documentation node and any resolved reference.</summary>
/// <param name="Kind">XML node classification, such as Element or Text.</param>
/// <param name="Name">Element name for an element node.</param>
/// <param name="Text">Character data for a text node.</param>
/// <param name="Attributes">Attribute names and values on this node.</param>
/// <param name="Children">Nested content in document order.</param>
/// <param name="ReferenceId">Internal ID resolved from the cref attribute, when available.</param>
public sealed record DocumentationNode(string Kind, string? Name, string? Text,
    IReadOnlyDictionary<string, string> Attributes, IReadOnlyList<DocumentationNode> Children, string? ReferenceId = null);
/// <summary>Origin, optional XPath and resolution outcome for inherited documentation.</summary>
/// <param name="TargetId">Visible symbol ID of the documentation source, when resolved.</param>
/// <param name="DocumentationId">Compiler documentation ID or original reference to the source.</param>
/// <param name="Path">Requested XPath expression, when supplied.</param>
/// <param name="Status">Resolution outcome for this source, including failed attempts.</param>
public sealed record DocumentationInheritance(string? TargetId, string? DocumentationId, string? Path, string Status);
/// <summary>Relative declaration location and whether its file was generated.</summary>
/// <param name="File">Normalized path relative to the input directory where possible.</param>
/// <param name="Line">One-based line of the declaration in this file.</param>
/// <param name="Generated">True when the source has generated-file indicators.</param>
public sealed record SourceDeclaration(string File, int Line, bool Generated);
/// <summary>Attribute target, type, constructor arguments and named arguments.</summary>
/// <param name="Display">Rendered attribute and its arguments.</param>
/// <param name="Type">Attribute class, when resolved.</param>
/// <param name="Target">Explicit application target, such as field or return, when present.</param>
/// <param name="ConstructorArguments">Positional argument text in constructor order.</param>
/// <param name="NamedArguments">Named argument text keyed by attribute member name.</param>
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
/// <param name="Name">Parameter identifier without variance syntax.</param>
/// <param name="Variance">Compiler variance classification.</param>
/// <param name="Constraints">Constraint list as ordered, linkable declaration fragments.</param>
/// <param name="ConstraintItems">Individual constraints in display order.</param>
/// <param name="Attributes">Attributes applied to this type parameter.</param>
public sealed record GenericParameterDocument(string Name, string Variance, IReadOnlyList<TextPart> Constraints,
    IReadOnlyList<string> ConstraintItems, IReadOnlyList<AttributeDocument> Attributes)
{
    /// <summary>Structured constraints with resolved type references.</summary>
    public IReadOnlyList<GenericConstraintDocument> ConstraintDetails { get; init; } = [];
}
/// <summary>A property or event accessor with its own visibility and modifiers.</summary>
/// <param name="Kind">Accessor method kind for a property or event.</param>
/// <param name="Accessibility">Declared access level of this accessor.</param>
/// <param name="Attributes">Attributes associated with the accessor method.</param>
/// <param name="Modifiers">Accessor modifiers in display order.</param>
public sealed record AccessorDocument(string Kind, string Accessibility, IReadOnlyList<AttributeDocument> Attributes, IReadOnlyList<string> Modifiers)
{
    /// <summary>Parameters in declaration order with passing modes and defaults.</summary>
    public IReadOnlyList<ParameterDocument> Parameters { get; init; } = [];
}
/// <summary>A method or indexer parameter with its type, passing mode, optional value and attributes.</summary>
/// <param name="Name">Parameter identifier.</param>
/// <param name="Type">Declared type, including array and nullable information.</param>
/// <param name="RefKind">Passing convention, such as Ref, In or Out.</param>
/// <param name="ScopedKind">Compiler classification of the scoped lifetime.</param>
/// <param name="IsParams">True when the parameter permits an expanded argument list.</param>
/// <param name="IsOptional">True when callers can omit the argument.</param>
/// <param name="DefaultValue">Display text for an explicit default, or null if absent.</param>
/// <param name="Attributes">Attributes attached to the parameter.</param>
public sealed record ParameterDocument(string Name, TypeReference Type, string RefKind, string ScopedKind,
    bool IsParams, bool IsOptional, string? DefaultValue, IReadOnlyList<AttributeDocument> Attributes)
{
    /// <summary>Typed default constant when an explicit value is available.</summary>
    public ConstantDocument? Default { get; init; }
}
/// <summary>A type reference in the declared API, classified by its role.</summary>
/// <param name="Kind">Role of the referenced type in this declaration.</param>
/// <param name="Type">Referenced type occurrence, including its generic components.</param>
/// <param name="MemberId">Member contributing this relationship, when applicable.</param>
public sealed record Relationship(string Kind, TypeReference Type, string? MemberId = null);
/// <summary>Original and resolved XML documentation, structured sections and reference mappings.</summary>
/// <param name="RawXml">Original compiler XML before expanding includes or inheritance.</param>
/// <param name="Xml">Resolved member XML, or an empty string when unavailable.</param>
/// <param name="References">Resolved cref values mapped to visible declaration IDs.</param>
/// <param name="InheritedFrom">First resolved inheritance source ID or compiler documentation ID, if present.</param>
public sealed record DocumentationComment(string RawXml, string Xml, IReadOnlyDictionary<string, string> References,
    string? InheritedFrom = null)
{
    /// <summary>Structured XML elements from the resolved documentation.</summary>
    public IReadOnlyList<DocumentationNode> Sections { get; init; } = [];
    /// <summary>Sources and outcomes of inheritdoc resolution.</summary>
    public IReadOnlyList<DocumentationInheritance> Inheritances { get; init; } = [];
}
/// <summary>A compiler, workspace or documentation diagnostic with optional location.</summary>
/// <param name="Severity">Diagnostic severity, such as Warning or Error.</param>
/// <param name="Code">Compiler or CodeDocs diagnostic identifier.</param>
/// <param name="Message">Diagnostic description.</param>
/// <param name="File">Relative source location when available.</param>
/// <param name="Line">One-based source line when available.</param>
public sealed record DiagnosticDocument(string Severity, string Code, string Message, string? File = null, int? Line = null);
/// <summary>A visible inherited declaration with links to the owning type and member when available.</summary>
/// <param name="DeclaringType">Display name of the declaring base type or interface.</param>
/// <param name="TypeId">ID of the declaring type if present in this snapshot.</param>
/// <param name="Name">Name of the inherited member.</param>
/// <param name="MemberId">ID of the original declaration when visible.</param>
/// <param name="Category">Member group used by the inherited summary.</param>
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
    /// <summary>Generic parameters and constraints declared on the extension block, independent of method arity.</summary>
    public IReadOnlyList<GenericParameterDocument> ExtensionTypeParameters { get; init; } = [];
    /// <summary>Receiver of a C# extension block, separate from the member's own parameters.</summary>
    public ParameterDocument? ExtensionReceiver { get; init; }
    /// <summary>Extended type of a classic extension method or an extension block member.</summary>
    public TypeReference? ExtensionTarget { get; init; }
    /// <summary>True for a constructor introduced by the type declaration.</summary>
    public bool IsPrimaryConstructor { get; init; }
    /// <summary>True for overloads whose short parameter types would be ambiguous within the declaring type.</summary>
    public bool UsesQualifiedNames { get; init; }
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
    /// <summary>Enum storage type, including the implicit int default. Null for other types or older exports.</summary>
    public TypeReference? EnumUnderlyingType { get; init; }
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
/// <param name="Name">Qualified namespace name, or an empty string for the global namespace.</param>
/// <param name="TypeIds">Visible type IDs across contributing projects.</param>
public sealed record NamespaceDocument(string Name, IReadOnlyList<string> TypeIds);
/// <summary>Build metadata, assembly attributes and type IDs for one loaded project.</summary>
/// <param name="Id">Project key used by type and project references.</param>
/// <param name="Name">Project name reported by the workspace.</param>
/// <param name="File">Project path relative to the input directory.</param>
/// <param name="AssemblyName">Name of the assembly produced by this project.</param>
/// <param name="TargetFramework">Framework name from assembly metadata, when available.</param>
/// <param name="LanguageVersion">Effective language version used to parse the project.</param>
/// <param name="NullableContext">Default nullable context for this compilation.</param>
/// <param name="PreprocessorSymbols">Active conditional compilation symbols in ordinal order.</param>
/// <param name="References">Names of compilation references, including external assemblies.</param>
/// <param name="Attributes">Assembly and module attributes collected during analysis.</param>
/// <param name="TypeIds">Visible type IDs owned by this project.</param>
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
/// <param name="Name">Input name without its file extension.</param>
/// <param name="Input">Input solution or project filename.</param>
/// <param name="ToolVersion">Version of CodeDocs that produced the snapshot.</param>
/// <param name="State">Analysis outcome. Check this before relying on complete results.</param>
/// <param name="Projects">Evaluated C# projects in this workspace.</param>
/// <param name="Namespaces">Namespaces grouped across projects.</param>
/// <param name="Types">Visible type declarations in stable ID order.</param>
/// <param name="Diagnostics">Compilation, workspace and documentation diagnostics.</param>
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
