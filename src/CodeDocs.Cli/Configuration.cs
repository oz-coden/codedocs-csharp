using System.Text.Json;
using System.Text.Json.Serialization;
using CodeDocs.Analysis;
using CodeDocs.Model;

namespace CodeDocs.Cli;

/// <summary>Reports an invalid argument or configuration value to the CLI.</summary>
public sealed class ArgumentExceptionWithUsage(string message) : Exception(message);
/// <summary>A resolved build plan with an optional live inspection query.</summary>
/// <param name="Options">Resolved input, output and analysis settings.</param>
/// <param name="Query">Filters for live inspection, or null for a documentation build.</param>
public sealed record Command(BuildOptions Options, CodeDocs.Rendering.OutlineQuery? Query);
/// <summary>Combines built-in defaults, codedocs.json and explicit command-line overrides.</summary>
public static class Configuration
{
    private sealed record Config
    {
        public string? Input { get; init; }
        public string? Output { get; init; }
        public string[]? Formats { get; init; }
        public string? Visibility { get; init; }
        public AnalysisConfig? Analysis { get; init; }
        public NotePaths? Documentation { get; init; }
        public HtmlConfig? Html { get; init; }
        public MarkdownConfig? Markdown { get; init; }
        public SourceConfig? Source { get; init; }
    }
    private sealed record NotePaths(string? Overview = null, Dictionary<string,string>? Projects = null, Dictionary<string,string>? Namespaces = null);
    private sealed record AnalysisConfig(string? OnIncomplete = null, string? Framework = null, string? Configuration = null);
    private sealed record HtmlConfig : HtmlPreferences { public bool Search { get; init; } = true; }
    private sealed record MarkdownConfig { public bool SingleFile { get; init; } }
    private sealed record SourceConfig { public bool ShowDeclarationFiles { get; init; } = true; }

    private static DocumentationText ReadNotes(NotePaths? files, string root, string destination, bool load)
    {
        if (files == null) return new();
        string Read(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !path.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentExceptionWithUsage("Expected a Markdown file in documentation.");
            var full = Path.GetFullPath(path, root);
            OutputTransaction.ProtectInput(full, destination);
            if (!load) return "";
            if (!File.Exists(full)) throw new ArgumentExceptionWithUsage("Missing documentation file: " + path);
            return File.ReadAllText(full);
        }
        return new()
        {
            Overview = files.Overview == null ? null : Read(files.Overview),
            Projects = (files.Projects ?? new()).ToDictionary(p => p.Key, p => Read(p.Value), StringComparer.Ordinal),
            Namespaces = (files.Namespaces ?? new()).ToDictionary(p => p.Key, p => Read(p.Value), StringComparer.Ordinal)
        };
    }

    /// <summary>Resolves build or inspect inputs relative to the specified directory and validates options.</summary>
    /// <exception cref="ArgumentExceptionWithUsage">Input discovery failed or an option is invalid.</exception>
    public static Command Parse(string[] args, string currentDirectory)
    {
        if (args.Length == 0 || args[0] is not ("build" or "inspect")) throw new ArgumentExceptionWithUsage("Expected: codedocs build|inspect [input] [options].");
        Config config = new();
        var configPath = Path.Combine(currentDirectory, "codedocs.json");
        if (File.Exists(configPath))
        {
            try
            {
                config = JsonSerializer.Deserialize<Config>(File.ReadAllText(configPath), new JsonSerializerOptions
                { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow })
                    ?? throw new ArgumentExceptionWithUsage("codedocs.json must contain an object.");
            }
            catch (JsonException e) { throw new ArgumentExceptionWithUsage("Invalid codedocs.json: " + e.Message); }
        }
        var html = config.Html ?? new HtmlConfig();
        if (html.Theme is not ("system" or "light" or "dark") ||
            html.Density is not ("compact" or "standard" or "comfortable") ||
            html.SidebarWidth is < 200 or > 480 || html.Pages == null ||
            html.Pages.Except(new HtmlPreferences().Pages, StringComparer.Ordinal).Any())
            throw new ArgumentExceptionWithUsage("Invalid HTML preferences or page name.");
        string? input = config.Input;
        var output = config.Output ?? "docs/api";
        var formats = config.Formats?.ToList() ?? ["html"];
        var visibility = config.Visibility ?? "public";
        var framework = config.Analysis?.Framework;
        var configuration = config.Analysis?.Configuration;
        var incomplete = config.Analysis?.OnIncomplete ?? "keep-existing";
        var search = config.Html?.Search ?? true;
        var single = config.Markdown?.SingleFile ?? false;
        var inspect = args[0] == "inspect";
        var showFiles = config.Source?.ShowDeclarationFiles ?? true;
        string? project = null, ns = null, type = null, member = null;
        string? query = null, id = null;
        int? limit = null;
        bool? implicitMembers = null;
        int offset = 0;
        bool typesOnly = false, json = false;
        bool verbose = false, clean = false, explicitInput = false, explicitFormats = false;
        for (var i = 1; i < args.Length; i++)
        {
            string Value()
            {
                if (++i >= args.Length || args[i].StartsWith('-')) throw new ArgumentExceptionWithUsage($"Missing value for {args[i - 1]}.");
                return args[i];
            }
            string NonEmpty()
            {
                var flag = args[i];
                var value = Value();
                return !string.IsNullOrWhiteSpace(value) ? value : throw new ArgumentExceptionWithUsage($"Empty value for {flag}.");
            }
            int Number(int minimum)
            {
                var flag = args[i];
                if (!int.TryParse(Value(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value) || value < minimum)
                    throw new ArgumentExceptionWithUsage($"{flag} requires an integer >= {minimum}.");
                return value;
            }
            if (inspect && args[i] is "-o" or "--output" or "--format" or "--single-file" or "--multi-file" or "--clean" or "--search" or "--no-search" or "--show-declaration-files" or "--hide-declaration-files")
                throw new ArgumentExceptionWithUsage(args[i] + " is only supported for build.");
            switch (args[i])
            {
                case "-o": case "--output": output = Value(); break;
                case "--format":
                    if (!explicitFormats) { formats.Clear(); explicitFormats = true; }
                    formats.Add(Value()); break;
                case "--framework": framework = NonEmpty(); break;
                case "--configuration": configuration = NonEmpty(); break;
                case "--visibility": visibility = Value(); break;
                case "--on-incomplete": incomplete = Value(); break;
                case "--project" when inspect: project = Value(); break;
                case "--namespace" when inspect: ns = Value(); break;
                case "--type" when inspect: type = Value(); break;
                case "--member" when inspect: member = Value(); break;
                case "--implicit" when inspect: implicitMembers = ParseImplicit(NonEmpty()); break;
                case "--query" when inspect: query = NonEmpty(); break;
                case "--id" when inspect: id = NonEmpty(); break;
                case "--limit" when inspect: limit = Number(1); break;
                case "--offset" when inspect: offset = Number(0); break;
                case "--json" when inspect: json = true; break;
                case "--types-only" when inspect: typesOnly = true; break;
                case "--multi-file": single = false; break;
                case "--search": search = true; break;
                case "--hide-declaration-files": showFiles = false; break;
                case "--show-declaration-files": showFiles = true; break;
                case "--single-file": single = true; break;
                case "--clean": clean = true; break;
                case "--no-search": search = false; break;
                case "--verbose": verbose = true; break;
                default:
                    if (args[i].StartsWith('-')) throw new ArgumentExceptionWithUsage("Unknown option: " + args[i]);
                    if (explicitInput) throw new ArgumentExceptionWithUsage("Specify one .sln, .slnx or .csproj input.");
                    input = args[i]; explicitInput = true; break;
            }
        }
        if (input is null)
        {
            var candidates = Directory.EnumerateFiles(currentDirectory).Where(f => IsInput(f)).Order(StringComparer.Ordinal).ToArray();
            if (candidates.Length != 1)
                throw new ArgumentExceptionWithUsage(candidates.Length == 0 ? "No .sln, .slnx or .csproj found in the current directory." : "Multiple inputs found; specify one explicitly:\n" + string.Join("\n", candidates.Select(Path.GetFileName)));
            input = candidates[0];
        }
        if (string.IsNullOrWhiteSpace(input) || !IsInput(input)) throw new ArgumentExceptionWithUsage("Input must be a .sln, .slnx or .csproj file.");
        input = Path.GetFullPath(input, currentDirectory);
        if (!File.Exists(input)) throw new ArgumentExceptionWithUsage("Input does not exist: " + input);
        if (string.IsNullOrWhiteSpace(output)) throw new ArgumentExceptionWithUsage("Output directory cannot be empty.");
        if (formats.Count == 0 || formats.Any(f => !CodeDocs.Rendering.SiteRenderer.Supports(f)))
            throw new ArgumentExceptionWithUsage("Formats must be html, markdown, or json.");
        if (!inspect && single && !formats.Contains("markdown")) throw new ArgumentExceptionWithUsage("--single-file requires --format markdown.");
        output = Path.GetFullPath(output, currentDirectory);
        if (!inspect) OutputTransaction.ProtectInput(configPath, output);
        if (framework != null && string.IsNullOrWhiteSpace(framework) ||
            configuration != null && string.IsNullOrWhiteSpace(configuration))
            throw new ArgumentExceptionWithUsage("Framework and configuration must be non-empty.");
        return new(new BuildOptions
        {
            Input = input, Output = output, Framework = framework, Configuration = configuration, Formats = formats.Distinct().Order(StringComparer.Ordinal).ToArray(),
            Visibility = visibility switch { "public" => Visibility.Public, "api" => Visibility.Api, "non-private" => Visibility.NonPrivate, "all" => Visibility.All, _ => throw new ArgumentExceptionWithUsage("Invalid visibility: " + visibility) },
            OnIncomplete = incomplete switch { "keep-existing" => IncompletePolicy.KeepExisting, "overwrite" => IncompletePolicy.Overwrite, "fail" => IncompletePolicy.Fail, _ => throw new ArgumentExceptionWithUsage("Invalid incomplete policy: " + incomplete) },
            Search = search, SingleFile = single, Clean = clean, Verbose = verbose,
            Html = html, Notes = inspect ? new() : ReadNotes(config.Documentation, currentDirectory, output, formats.Contains("html")),
            ShowDeclarationFiles = showFiles
        }, inspect ? new(project, ns, type, member, typesOnly)
        { Text = query, Id = id, Implicit = implicitMembers, Limit = limit, Offset = offset, Json = json } : null);
    }
    internal static bool? ParseImplicit(string value) => value switch
    {
        "include" => null, "exclude" => false, "only" => true,
        _ => throw new ArgumentExceptionWithUsage("Use --implicit include, exclude or only.")
    };
    private static bool IsInput(string path) =>
        WorkspaceLoader.IsSolution(path) || Path.GetExtension(path).Equals(".csproj", StringComparison.OrdinalIgnoreCase);
}
