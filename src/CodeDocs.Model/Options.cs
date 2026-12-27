namespace CodeDocs.Model;

/// <summary>Resolved settings for one build. CLI overrides take precedence over the configuration file.</summary>
public sealed record BuildOptions
{
    /// <summary>Path to the solution or project being analyzed.</summary>
    public required string Input { get; init; }
    /// <summary>Dedicated output directory. A successful commit replaces this entire directory.</summary>
    public required string Output { get; init; }
    /// <summary>Output formats. Defaults to HTML. Multiple formats receive separate subdirectories.</summary>
    public IReadOnlyList<string> Formats { get; init; } = ["html"];
    /// <summary>Optional target framework moniker passed to MSBuild. Null selects the workspace default.</summary>
    public string? Framework { get; init; }
    /// <summary>Optional MSBuild configuration such as Release.</summary>
    public string? Configuration { get; init; }
    /// <summary>Controls which declarations enter the snapshot. Defaults to Public.</summary>
    public Visibility Visibility { get; init; } = Visibility.Public;
    /// <summary>Defaults to KeepExisting. Only Overwrite allows the CLI to publish a partial compilation.</summary>
    public IncompletePolicy OnIncomplete { get; init; } = IncompletePolicy.KeepExisting;
    /// <summary>Publisher defaults for the generated reference.</summary>
    public HtmlPreferences Html { get; init; } = new();
    /// <summary>Loaded Markdown content for project, namespace and overview pages.</summary>
    public DocumentationText Notes { get; init; } = new();
    /// <summary>Enable local HTML search and its index. Enabled by default.</summary>
    public bool Search { get; init; } = true;
    /// <summary>Combine Markdown pages into api.md. Defaults to false.</summary>
    public bool SingleFile { get; init; }
    /// <summary>Show declaration locations in HTML and Markdown by default.</summary>
    public bool ShowDeclarationFiles { get; init; } = true;
    /// <summary>Allow replacing an unmanaged directory. Does not bypass protected input checks.</summary>
    public bool Clean { get; init; }
    /// <summary>Print detailed diagnostics to the CLI error stream.</summary>
    public bool Verbose { get; init; }
}

/// <summary>HTML reader defaults and optional assets.</summary>
public record HtmlPreferences
{
    /// <summary>Color scheme. Choose system (default), light or dark.</summary>
    public string Theme { get; init; } = "system";
    /// <summary>Reading density. Choose compact, standard (default) or comfortable.</summary>
    public string Density { get; init; } = "standard";
    /// <summary>Wrap code at the edge of the reading pane. Enabled by default.</summary>
    public bool Wrap { get; init; } = true;
    /// <summary>Write a local CLI index for searchable HTML when no separate JSON export is requested.</summary>
    public bool Snapshot { get; init; } = true;
    /// <summary>Generate link previews and their local index. Enabled by default.</summary>
    public bool Preview { get; init; } = true;
    /// <summary>Initial sidebar width in pixels. Defaults to 260. The CLI accepts 200 through 480.</summary>
    public int SidebarWidth { get; init; } = 260;
    /// <summary>Optional page names. An empty array disables auxiliary indexes.</summary>
    public string[] Pages { get; init; } = ["tree", "index", "obsolete", "constants", "extensions", "attributes", "uses", "help"];
}

/// <summary>Loaded optional Markdown notes. Values contain text, not paths.</summary>
public sealed record DocumentationText
{
    /// <summary>Introductory Markdown for the overview page.</summary>
    public string? Overview { get; init; }
    /// <summary>Project descriptions keyed by relative project path or project name.</summary>
    public Dictionary<string,string> Projects { get; init; } = new();
    /// <summary>Namespace descriptions keyed by fully qualified namespace.</summary>
    public Dictionary<string,string> Namespaces { get; init; } = new();
}
