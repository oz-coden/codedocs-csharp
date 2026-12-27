using CodeDocs.Model;
using Microsoft.CodeAnalysis;

namespace CodeDocs.Analysis;

internal sealed class SymbolIndex(List<DiagnosticDocument> diagnostics)
{
    private readonly Dictionary<(AssemblyIdentity, string), List<(Compilation Compilation, string Id)>> entries = [];
    private readonly HashSet<string> warned = new(StringComparer.Ordinal);

    internal static string ProjectId(CompilationUnit unit) => unit.File + "|" + unit.Name;
    private static string Id(CompilationUnit unit, string docId) => ProjectId(unit) + "::" + docId;
    internal static string Id(CompilationUnit unit, ISymbol symbol) =>
        Id(unit, symbol.GetDocumentationCommentId() ?? symbol.Kind + ":" + symbol.ToDisplayString());

    internal void Register(CompilationUnit unit, ISymbol symbol)
    {
        if (symbol.GetDocumentationCommentId() is not { } docId) return;
        var compilation = unit.Compilation;
        var key = (compilation.Assembly.Identity, docId);
        if (!entries.TryGetValue(key, out var values)) entries[key] = values = [];
        values.Add((compilation, Id(unit, docId)));
    }

    internal string? Resolve(Compilation source, ISymbol? symbol)
    {
        if (symbol is IMethodSymbol { PartialDefinitionPart: { } definition }) symbol = definition;
        if (symbol?.ContainingAssembly is not { } assembly ||
            symbol.OriginalDefinition.GetDocumentationCommentId() is not { } docId ||
            !entries.TryGetValue((assembly.Identity, docId), out var candidates)) return null;

        // Compilation references distinguish targets with identical assembly identities.
        var owner = ReferenceEquals(source.Assembly, assembly) ? source :
            (source.GetMetadataReference(assembly) as CompilationReference)?.Compilation;
        var matches = owner is null ? candidates :
            candidates.Where(c => ReferenceEquals(c.Compilation, owner)).ToList();
        if (matches.Count == 1) return matches[0].Id;
        if (matches.Count > 1 && warned.Add(assembly.Identity + "|" + docId))
            diagnostics.Add(new("Warning", "CDREF001", $"Ambiguous reference to {docId} in {assembly.Identity}. Link omitted."));
        return null;
    }
}
