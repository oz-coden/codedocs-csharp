using System.Runtime.CompilerServices;
using CodeDocs.Model;
using Microsoft.Build.Locator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;

namespace CodeDocs.Analysis;

public static class WorkspaceLoader
{
    public static Task<SolutionDocument> LoadAsync(string input, Visibility visibility, CancellationToken cancellationToken = default, string? framework = null, string? configuration = null)
    {
        if (!MSBuildLocator.IsRegistered) MSBuildLocator.RegisterDefaults();
        return LoadRegisteredAsync(Path.GetFullPath(input), visibility, cancellationToken, framework, configuration);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<SolutionDocument> LoadRegisteredAsync(string input, Visibility visibility, CancellationToken cancellationToken,
        string? framework, string? configuration)
    {
        var properties = new Dictionary<string,string>();
        if (configuration != null) properties["Configuration"] = configuration;
        if (framework != null) properties["TargetFramework"] = framework;
        using var workspace = MSBuildWorkspace.Create(properties);
        workspace.LoadMetadataForReferencedProjects = false;
        var diagnostics = new System.Collections.Concurrent.ConcurrentQueue<DiagnosticDocument>();
        using var registration = workspace.RegisterWorkspaceFailedHandler(e =>
            diagnostics.Enqueue(new(e.Diagnostic.Kind == WorkspaceDiagnosticKind.Failure ? "Error" : "Warning", "MSBUILD", e.Diagnostic.Message)));
        Solution solution;
        if (Path.GetExtension(input).Equals(".sln", StringComparison.OrdinalIgnoreCase))
            solution = await workspace.OpenSolutionAsync(input, cancellationToken: cancellationToken);
        else
            solution = (await workspace.OpenProjectAsync(input, cancellationToken: cancellationToken)).Solution;
        var snapshot = diagnostics.ToArray();
        if (snapshot.Any(d => d.Severity == "Error"))
            return new(Path.GetFileNameWithoutExtension(input), Path.GetFileName(input), ProductInfo.Version,
                AnalysisState.Fatal, [], [], [], snapshot.OrderBy(d => d.Message, StringComparer.Ordinal).ToArray());
        var units = new List<CompilationUnit>();
        var root = Path.GetDirectoryName(input)!;
        foreach (var project in solution.Projects.OrderBy(p => p.FilePath, StringComparer.Ordinal).ThenBy(p => p.Name, StringComparer.Ordinal))
        {
            if (project.Language != LanguageNames.CSharp)
            {
                diagnostics.Enqueue(new("Warning", "UNSUPPORTED_LANGUAGE", $"Skipped non-C# project {project.Name}."));
                continue;
            }
            var compilation = await project.GetCompilationAsync(cancellationToken);
            if (compilation is null) throw new InvalidOperationException($"Could not construct compilation for {project.Name}.");
            var file = Path.GetRelativePath(root, project.FilePath!).Replace('\\', '/');
            units.Add(new(project.Name, file, compilation));
        }
        if (units.Count == 0) throw new InvalidOperationException("No C# projects could be loaded.");
        snapshot = diagnostics.ToArray();
        if (snapshot.Any(d => d.Severity == "Error"))
            return new(Path.GetFileNameWithoutExtension(input), Path.GetFileName(input), ProductInfo.Version,
                AnalysisState.Fatal, [], [], [], snapshot.OrderBy(d => d.Message, StringComparer.Ordinal).ToArray());
        return new SymbolAnalyzer(units, root, visibility).Analyze(Path.GetFileName(input), snapshot)
            with { Framework = framework, Configuration = configuration };
    }
}

public sealed record CompilationUnit(string Name, string File, Compilation Compilation);
