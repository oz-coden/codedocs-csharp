using System.Runtime.CompilerServices;
using CodeDocs.Model;
using Microsoft.Build.Locator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;

namespace CodeDocs.Analysis;

/// <summary>Loads trusted C# projects and solutions using the installed SDK and restored dependencies.</summary>
public static class WorkspaceLoader
{
    /// <summary>Recognizes classic and XML solution file names, independent of filesystem case sensitivity.</summary>
    public static bool IsSolution(string path) => Path.GetExtension(path).ToLowerInvariant() is ".sln" or ".slnx";

    /// <summary>Evaluates a project or solution, including project references, and collects visible API declarations.</summary>
    /// <returns>Check State before publishing. Compilation errors produce Partial. Workspace failures can produce Fatal or throw.</returns>
    /// <remarks>Framework and configuration override MSBuild properties only when supplied. Project evaluation can run build logic.</remarks>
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
        if (IsSolution(input))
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

/// <summary>A Roslyn compilation with its workspace name and root-relative project path.</summary>
/// <param name="Name">Project name as reported by the workspace.</param>
/// <param name="File">Project path relative to the input directory.</param>
/// <param name="Compilation">Compilation evaluated with the selected references and build properties.</param>
public sealed record CompilationUnit(string Name, string File, Compilation Compilation);
