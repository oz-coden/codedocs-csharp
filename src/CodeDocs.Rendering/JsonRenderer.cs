using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using CodeDocs.Model;

namespace CodeDocs.Rendering;

internal static class JsonVersions
{
    public const int Api = 1;
    public const int Query = 1;
}

/// <summary>Serializes the semantic model without presentation-specific transformations.</summary>
public static class JsonRenderer
{
    // Only explicitly selected properties cross the v1 export boundary.
    private static readonly Dictionary<Type, HashSet<string>> Fields = new()
    {
        [typeof(TextPart)] = ["Text", "TargetId"],
        [typeof(TypeReference)] = ["Display", "TargetId", "Kind", "Arguments", "NullableAnnotation", "Name", "MetadataName", "QualifiedName", "Namespace", "AssemblyIdentity", "IsValueType", "IsReferenceType", "IsNativeInteger", "IsUnboundGenericType", "ContainingType", "TupleElements", "ArrayRank", "IsSZArray", "ElementType", "PointedAtType", "FunctionPointer", "TypeParameter"],
        [typeof(TupleElementDocument)] = ["Name", "IsExplicitlyNamed", "Type"],
        [typeof(TypeParameterReference)] = ["Ordinal", "Kind", "DeclaringDocumentationId"],
        [typeof(FunctionPointerParameterDocument)] = ["Type", "RefKind", "ScopedKind"],
        [typeof(FunctionPointerDocument)] = ["ReturnType", "ReturnRefKind", "CallingConvention", "UnmanagedCallingConventionTypes", "Parameters"],
        [typeof(ConstantDocument)] = ["Kind", "Type", "Display", "IsNull", "Value", "ReferencedType", "Elements"],
        [typeof(GenericConstraintDocument)] = ["Kind", "Display", "Type", "Declaration"],
        [typeof(DocumentationNode)] = ["Kind", "Name", "Text", "Attributes", "Children", "ReferenceId"],
        [typeof(DocumentationInheritance)] = ["TargetId", "DocumentationId", "Path", "Status"],
        [typeof(SourceDeclaration)] = ["File", "Line", "Generated"],
        [typeof(AttributeDocument)] = ["Display", "Type", "Target", "ConstructorArguments", "NamedArguments", "ConstructorId", "ConstructorValues", "NamedValues"],
        [typeof(GenericParameterDocument)] = ["Name", "Variance", "Constraints", "ConstraintItems", "Attributes", "ConstraintDetails"],
        [typeof(AccessorDocument)] = ["Kind", "Accessibility", "Attributes", "Modifiers", "Parameters"],
        [typeof(ParameterDocument)] = ["Name", "Type", "RefKind", "ScopedKind", "IsParams", "IsOptional", "DefaultValue", "Attributes", "Default"],
        [typeof(Relationship)] = ["Kind", "Type", "MemberId"],
        [typeof(DocumentationComment)] = ["RawXml", "Xml", "References", "InheritedFrom", "Sections", "Inheritances"],
        [typeof(DiagnosticDocument)] = ["Severity", "Code", "Message", "File", "Line"],
        [typeof(InheritedMemberDocument)] = ["DeclaringType", "TypeId", "Name", "MemberId", "Category"],
        [typeof(MemberDocument)] = ["Category", "ValueType", "Parameters", "ExplicitImplementations", "Accessors", "AccessorDetails", "ConstantValue", "Constant", "ReturnRefKind", "IsExtensionMethod", "ExtensionTypeParameters", "ExtensionReceiver", "ExtensionTarget", "IsPrimaryConstructor", "Id", "DocumentationId", "Name", "Accessibility", "Declaration", "Modifiers", "Declarations", "Attributes", "Documentation", "GenericParameters", "Relationships", "IsImplicitlyDeclared", "Anchor"],
        [typeof(TypeDocument)] = ["Namespace", "ProjectId", "Kind", "ContainingTypeId", "BaseType", "Interfaces", "Members", "InheritedMembers", "DelegateSignature", "Id", "DocumentationId", "Name", "Accessibility", "Declaration", "Modifiers", "Declarations", "Attributes", "Documentation", "GenericParameters", "Relationships", "IsImplicitlyDeclared", "Anchor"],
        [typeof(NamespaceDocument)] = ["Name", "TypeIds"],
        [typeof(ProjectDocument)] = ["Id", "Name", "File", "AssemblyName", "TargetFramework", "LanguageVersion", "NullableContext", "PreprocessorSymbols", "References", "Attributes", "TypeIds", "ReferencedProjectIds", "AssemblyVersion"],
    };

    private static readonly JsonSerializerOptions Options = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            if (!Fields.TryGetValue(info.Type, out var fields)) return;
            for (int i = info.Properties.Count - 1; i >= 0; i--)
                if (info.Properties[i].AttributeProvider is not System.Reflection.PropertyInfo property || !fields.Contains(property.Name))
                    info.Properties.RemoveAt(i);
        });
        return new()
        {
            TypeInfoResolver = resolver, WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
            Converters = { new JsonStringEnumConverter() }
        };
    }

    /// <summary>Returns a versioned JSON export of the visible API, diagnostics and analysis settings.</summary>
    public static string Serialize(SolutionDocument document) => JsonSerializer.Serialize(new
    {
        SchemaVersion = JsonVersions.Api, document.Name, document.Input, document.ToolVersion, document.State, document.Visibility, document.Framework, document.Configuration,
        document.Projects, document.Namespaces, document.Types, document.Diagnostics
    }, Options);

    /// <summary>Writes api.json for offline queries and structured consumers.</summary>
    public static void Render(SolutionDocument document, string directory) =>
        RenderOutput.Write(directory, "api.json", Serialize(document));
}
