using System.Globalization;
using CodeDocs.Model;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CodeDocs.Analysis;

/// <summary>Projects Roslyn compilations into a shared documentation model using the requested visibility.</summary>
public sealed class SymbolAnalyzer(IReadOnlyList<CompilationUnit> units, string root, Visibility visibility)
{
    /// <summary>Builds a fresh symbol index and returns a deterministic snapshot. Ambiguous IDs are diagnosed and omitted.</summary>
    public SolutionDocument Analyze(string input, IEnumerable<DiagnosticDocument>? initialDiagnostics = null)
    {
        var diagnostics = initialDiagnostics?.ToList() ?? [];
        var policy = new VisibilityPolicy(visibility);
        var index = new SymbolIndex(diagnostics);
        var projects = new List<ProjectDocument>();
        var types = new List<TypeDocument>();

        // Resolve references only after every project's visible symbols have been registered.
        var inputs = units.Select(unit => (Unit: unit, Types: Types(unit.Compilation.Assembly.GlobalNamespace)
            .Where(policy.Visible).ToArray())).ToArray();
        foreach (var (unit, visible) in inputs)
        {
            foreach (var type in visible)
            {
                index.Register(unit, type);
                foreach (var member in policy.VisibleMembers(type)) index.Register(unit, member);
            }
        }

        foreach (var (unit, visible) in inputs)
        {
            var reader = new SymbolReader(unit, policy, index, diagnostics, Relative);
            foreach (var diagnostic in unit.Compilation.GetDiagnostics().Where(d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning))
            {
                var span = diagnostic.Location.GetLineSpan();
                diagnostics.Add(new(diagnostic.Severity.ToString(), diagnostic.Id, diagnostic.GetMessage(CultureInfo.InvariantCulture),
                    diagnostic.Location.IsInSource ? Relative(span.Path) : null,
                    diagnostic.Location.IsInSource ? span.StartLinePosition.Line + 1 : null));
            }
            var projectTypes = reader.Read(visible);
            types.AddRange(projectTypes);
            projects.Add(Project(unit, reader.AssemblyAttributes, projectTypes));
        }

        var orderedTypes = types.OrderBy(t => t.Id, StringComparer.Ordinal).ToArray();
        var orderedDiagnostics = diagnostics.Select(d => d with { Message = d.Message.Replace(root + Path.DirectorySeparatorChar, "", StringComparison.Ordinal) })
            .Distinct().OrderBy(d => d.File, StringComparer.Ordinal).ThenBy(d => d.Line)
            .ThenBy(d => d.Code, StringComparer.Ordinal).ThenBy(d => d.Message, StringComparer.Ordinal).ToArray();
        return new(Path.GetFileNameWithoutExtension(input), Path.GetFileName(input), ProductInfo.Version,
            orderedDiagnostics.Any(d => d.Severity == "Error") ? AnalysisState.Partial : AnalysisState.Success,
            projects.OrderBy(p => p.Id, StringComparer.Ordinal).ToArray(),
            orderedTypes.GroupBy(t => t.Namespace).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new NamespaceDocument(g.Key, g.Select(t => t.Id).ToArray())).ToArray(),
            orderedTypes, orderedDiagnostics) { Visibility = visibility };
    }

    private ProjectDocument Project(CompilationUnit unit, IReadOnlyList<AttributeDocument> attributes, TypeDocument[] types)
    {
        var compilation = unit.Compilation;
        var parse = compilation.SyntaxTrees.FirstOrDefault()?.Options as CSharpParseOptions;
        return new(SymbolIndex.ProjectId(unit), unit.Name, unit.File, compilation.AssemblyName ?? unit.Name,
            TargetFramework(compilation), parse?.LanguageVersion.ToString() ?? "Default",
            (compilation.Options as CSharpCompilationOptions)?.NullableContextOptions.ToString() ?? "Unknown",
            parse?.PreprocessorSymbolNames.Order(StringComparer.Ordinal).ToArray() ?? [],
            compilation.References.Select(r => r.Display is null ? "<compilation>" : Path.GetFileName(r.Display))
                .Order(StringComparer.Ordinal).ToArray(), attributes, types.Select(t => t.Id).ToArray())
        {
            AssemblyVersion = compilation.Assembly.Identity.Version.ToString(),
            ReferencedProjectIds = compilation.References.OfType<CompilationReference>()
                .SelectMany(r => units.Where(u => ReferenceEquals(u.Compilation, r.Compilation)))
                .Select(SymbolIndex.ProjectId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()
        };
    }

    private static string? TargetFramework(Compilation compilation) => compilation.Assembly.GetAttributes()
        .FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == "System.Runtime.Versioning.TargetFrameworkAttribute")?.ConstructorArguments.FirstOrDefault().Value as string;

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
}
