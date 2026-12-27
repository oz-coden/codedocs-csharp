using CodeDocs.Model;

namespace CodeDocs.Rendering;

// Search metadata is independent of URLs, grouping and renderer layout.
internal record SearchEntry(string Name, string Scope, string Summary, string Kind, string Project, string Namespace,
    string Signature = "", string Call = "", string Returns = "", string[]? Param = null,
    string[]? Attribute = null, string Extends = "", string[]? Implements = null,
    bool? Static = null, bool? Async = null, bool? Obsolete = null, bool? Implicit = null, bool? Generated = null,
    string? FullReturns = null, string[]? FullParam = null, string? FullExtends = null, string[]? FullImplements = null)
{
    internal bool HasSummary => !string.IsNullOrWhiteSpace(Summary);

    internal static string Qualified(TypeDocument type) =>
        type.Namespace.Length == 0 ? type.Name : type.Namespace + "." + type.Name;

    internal static string DisplayName(TypeDocument type, SymbolDocument symbol) =>
        SymbolKinds.Of(symbol) == ApiKind.Constructor ? type.Name : symbol.Name;

    internal static SearchEntry Create(ProjectDocument project, TypeDocument type, SymbolDocument symbol)
    {
        var m = symbol as MemberDocument;
        var name = DisplayName(type, symbol);
        var signature = m ?? type.DelegateSignature;
        var types = signature?.Parameters.Select(p => p.Type).ToArray() ?? [];
        var args = types.Select(p => p.Display).ToArray();
        var result = SymbolKinds.Of(symbol) == ApiKind.Constructor ? null : signature?.ValueType;
        var parent = m == null ? type.BaseType : null;
        var interfaces = m == null ? type.Interfaces : [];
        return new(name, m == null ? type.Namespace : Qualified(type), DocumentationContent.Summary(symbol.Documentation),
            SymbolKinds.Key(symbol), project.Name, type.Namespace,
            Presentation.Signature(symbol).ReplaceLineEndings(" "), m == null ? "" : name + "(" + string.Join(",", args) + ")",
            result?.Display ?? "", args, symbol.Attributes.Select(a => a.Type?.Display ?? a.Display).ToArray(),
            parent?.Display ?? "", interfaces.Select(i => i.Display).ToArray(),
            symbol.Modifiers.Contains("static"), symbol.Modifiers.Contains("async"), SymbolKinds.Obsolete(symbol) != null,
            symbol.IsImplicitlyDeclared, symbol.Declarations.Any(d => d.Generated),
            result?.QualifiedName, types.Select(p => p.QualifiedName).ToArray(), parent?.QualifiedName,
            interfaces.Select(i => i.QualifiedName).ToArray());
    }
}
