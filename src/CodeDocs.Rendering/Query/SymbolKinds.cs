using CodeDocs.Model;

namespace CodeDocs.Rendering;

internal static class SymbolKinds
{
    internal static AttributeDocument? Obsolete(SymbolDocument symbol) =>
        symbol.Attributes.FirstOrDefault(a => a.Type is { Namespace: "System", Name: "ObsoleteAttribute" });

    internal static string Category(MemberDocument m) => m switch
    {
        { Category: "Fields", Constant: not null } => "Constants",
        { IsExtensionMethod: true } => "Extension Methods",
        _ => m.Category
    };

    internal static string Singular(string kind) => kind switch
    {
        "Classes" => "Class", "Properties" => "Property", "Record structs" => "Record struct",
        "Extension Methods" => "Extension", "Explicit Interface Implementations" => "Explicit",
        _ => kind.TrimEnd('s')
    };
}
