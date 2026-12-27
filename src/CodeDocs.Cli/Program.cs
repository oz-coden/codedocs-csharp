using CodeDocs.Analysis;
using CodeDocs.Model;

namespace CodeDocs.Cli;

/// <summary>Runs builds, live inspection and offline queries.</summary>
public static class Program
{
    /// <summary>Uses the current directory and standard process streams for one CLI invocation.</summary>
    public static async Task<int> Main(string[] args) => await RunAsync(args, Environment.CurrentDirectory, Console.Out, Console.Error);

    /// <summary>Applies the incomplete-output policy before creating a transaction. Offline commands skip project loading.</summary>
    /// <returns>Zero for success, one for failure or cancellation, two for partial analysis, three for usage errors or an unmatched filtered live query.</returns>
    public static async Task<int> RunAsync(string[] args, string currentDirectory, TextWriter output, TextWriter error, CancellationToken cancellationToken = default)
    {
        if (args.SequenceEqual(new[] { "--version" })) { await output.WriteLineAsync("CodeDocs.CSharp " + ProductInfo.Version); return 0; }
        if (args.SequenceEqual(new[] { "--help" }) || args is [_, "--help"] && (args[0] is "build" or "inspect" || SnapshotCommands.Supports(args[0])))
        { await output.WriteLineAsync(Help); return 0; }
        BuildOptions? options = null;
        try
        {
            if (args.Length > 0 && SnapshotCommands.Supports(args[0]))
                return await SnapshotCommands.RunAsync(args, currentDirectory, output, cancellationToken);
            var command = Configuration.Parse(args, currentDirectory);
            options = command.Options;
            var document = await WorkspaceLoader.LoadAsync(options.Input, options.Visibility, cancellationToken, options.Framework, options.Configuration);
            var inspect = command.Query != null;
            await (inspect ? error : output).WriteLineAsync($"Projects: {document.Projects.Count}\nTypes: {document.Types.Count}\nMembers: {document.Types.Sum(t => t.Members.Count)}\nWarnings: {document.Diagnostics.Count(d => d.Severity == "Warning")}\nCompilation errors: {document.Diagnostics.Count(d => d.Severity == "Error")}\nAnalysis: {document.State}");
            foreach (var diagnostic in document.Diagnostics.Where(d => options.Verbose || d.Severity == "Error"))
                await error.WriteLineAsync($"{diagnostic.File}{(diagnostic.Line is null ? "" : ":" + diagnostic.Line)} {diagnostic.Severity} {diagnostic.Code}: {diagnostic.Message}".TrimStart());
            if (document.State == AnalysisState.Fatal) return 1;
            if (document.State == AnalysisState.Partial && options.OnIncomplete != IncompletePolicy.Overwrite)
            {
                await error.WriteLineAsync(options.OnIncomplete == IncompletePolicy.KeepExisting
                    ? "Incomplete compilation: existing output was kept. Use --on-incomplete overwrite to allow partial output."
                    : "Compilation errors: generation failed according to analysis.onIncomplete=fail.");
                return 2;
            }
            if (command.Query is { } query)
            {
                var count = CodeDocs.Rendering.OutlineRenderer.Write(document, query, output, cancellationToken);
                if (count == 0 && query.HasFilter)
                    throw new ArgumentExceptionWithUsage("No matching visible API.");
                return document.State == AnalysisState.Success ? 0 : 2;
            }
            using var transaction = new OutputTransaction(options);
            transaction.Render(document, options, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            transaction.Commit();
            await output.WriteLineAsync("Output: " + options.Output);
            return document.State == AnalysisState.Success ? 0 : 2;
        }
        catch (CodeDocs.Rendering.QueryException e) { await error.WriteLineAsync(e.Message); return 3; }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException) when (args.FirstOrDefault() is "inspect" or "search")
        { await error.WriteLineAsync("Query timed out."); return 3; }
        catch (ArgumentExceptionWithUsage e) { await error.WriteLineAsync(e.Message); return 3; }
        catch (OperationCanceledException) { await error.WriteLineAsync("Generation cancelled; existing output was kept."); return 1; }
        catch (Exception e)
        {
            await error.WriteLineAsync(options?.Verbose == true ? e.ToString() : e.Message);
            return 1;
        }
    }
    private const string Help = """
        CodeDocs.CSharp — compiler-oriented C# API documentation

        codedocs build [input.sln|input.slnx|input.csproj] [--framework TFM] [--configuration NAME] [options]
        codedocs search SNAPSHOT QUERY       Search saved declarations without running MSBuild
        codedocs show SNAPSHOT ID            Show a declaration with its declaring type or a page of its members
        codedocs uses SNAPSHOT ID            Find references in visible declarations and documentation
        codedocs coverage SNAPSHOT [--missing]  Count XML summaries and optionally list all missing ones (excludes implicit symbols by default)
        codedocs diff OLD NEW                Compare IDs, qualified API types, modifiers, constraints and targeted attributes
        codedocs mcp SNAPSHOT                Serve read-only search, show and uses over stdio
        SNAPSHOT is a build directory, api.json or lookup.json.br.
        Offline queries support --json and --implicit include|exclude|only.
        Except coverage, offline queries support --offset N and --limit N (default 20).

        codedocs inspect [input.sln|input.slnx|input.csproj] [--types-only] [--project NAME] [--namespace NAME] [--type NAME] [--member NAME]
                         [--query TEXT] [--implicit include|exclude|only] [--id ID] [--limit N] [--offset N] [--json]
        inspect writes declarations to stdout and diagnostics to stderr. Filters combine with AND.
        --query searches names, signatures and XML summaries. Use uppercase AND, OR, NOT,
        parentheses, quoted phrases, or /pattern/i. Adjacent terms are ANDed.
        Fields: name, kind, project, namespace, scope, summary, signature, returns, param,
        static, async, obsolete, implicit, generated, documented, extends, implements, attribute.
        Example: "kind:method documented:false" finds methods without a nonempty XML summary.
        Other filters are exact and case-sensitive. --id selects a symbol using its JSON id.
        --offset skips N matches. --limit returns at most N matches (default: all).
        --json writes a compact result page with IDs, internal references and total count.
        Use --visibility, --verbose and --on-incomplete with either command.

        -o, --output <directory>         Output directory (default: docs/api)
        --format <html|markdown|json>    Repeat to select multiple formats
        --visibility <public|api|non-private|all>
        --on-incomplete <keep-existing|overwrite|fail>
        --single-file                   Write Markdown to api.md
        --multi-file                    Write separate Markdown files
        --search                        Enable HTML search
        --show-declaration-files        Show declaration locations in HTML and Markdown
        --hide-declaration-files        Hide declaration locations in HTML and Markdown
        --clean                         Adopt/replace an unmanaged output directory
        --no-search                     Disable HTML search
        --verbose                       Print all diagnostics
        --help                          Show usage
        --version                       Show version

        Reads codedocs.json from the current directory only. CLI values override it.
        Restore the target project with dotnet restore before generating documentation.
        Multiple formats are placed in html/, markdown/, and json/ subdirectories.
        Output is always a complete snapshot; obsolete generated files are removed.
        Exit codes: 0 success; 1 fatal failure; 2 incomplete compilation; 3 invalid arguments/configuration.
        """;
}
