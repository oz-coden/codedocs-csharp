using CodeDocs.Model;

namespace CodeDocs.Rendering;

// The persisted v1 group names are decoded at this boundary. Search keys and
// display headings can change independently of the format consumed by old files.
internal enum ApiKind
{
    Unknown, Class, Struct, Record, RecordStruct, Interface, Enum, Delegate,
    Constructor, Field, Constant, EnumMember, Property, Indexer, Event, Method,
    Extension, Explicit, Operator, Conversion
}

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

    internal static ApiKind Of(SymbolDocument symbol) =>
        Parse(symbol is MemberDocument member ? Category(member) : ((TypeDocument)symbol).Kind);

    private static ApiKind Parse(string group) => group switch
    {
        "Classes" => ApiKind.Class, "Structs" => ApiKind.Struct, "Records" => ApiKind.Record,
        "Record structs" => ApiKind.RecordStruct, "Interfaces" => ApiKind.Interface, "Enums" => ApiKind.Enum,
        "Delegates" => ApiKind.Delegate, "Constructors" => ApiKind.Constructor, "Fields" => ApiKind.Field,
        "Constants" => ApiKind.Constant, "Enum Members" => ApiKind.EnumMember, "Properties" => ApiKind.Property,
        "Indexers" => ApiKind.Indexer, "Events" => ApiKind.Event, "Methods" => ApiKind.Method,
        "Extension Methods" => ApiKind.Extension, "Explicit Interface Implementations" => ApiKind.Explicit,
        "Operators" => ApiKind.Operator, "Conversions" => ApiKind.Conversion, _ => ApiKind.Unknown
    };

    internal static string Key(SymbolDocument symbol) => Of(symbol) switch
    {
        ApiKind.RecordStruct => "Record struct",
        ApiKind.EnumMember => "Enum Member",
        ApiKind.Unknown => symbol is MemberDocument m ? m.Category : ((TypeDocument)symbol).Kind,
        var kind => kind.ToString()
    };
}
