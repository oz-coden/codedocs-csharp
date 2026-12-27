namespace CodeDocs.Model;

public sealed record BuildOptions
{
    public required string Input { get; init; }
    public required string Output { get; init; }
    public IReadOnlyList<string> Formats { get; init; } = ["html"];
    /// <summary>Optional target framework moniker passed to MSBuild. Null selects the workspace default.</summary>
    public string? Framework { get; init; }
    /// <summary>Optional MSBuild configuration such as Release.</summary>
    public string? Configuration { get; init; }
    public Visibility Visibility { get; init; } = Visibility.Public;
    public IncompletePolicy OnIncomplete { get; init; } = IncompletePolicy.KeepExisting;
    public HtmlPreferences Html { get; init; } = new();
    public DocumentationText Notes { get; init; } = new();
    public bool Search { get; init; } = true;
    public bool SingleFile { get; init; }
    public bool ShowDeclarationFiles { get; init; } = true;
    public bool Clean { get; init; }
    public bool Verbose { get; init; }
}

public record HtmlPreferences
{
    public string Theme { get; init; } = "system";
    public string Density { get; init; } = "standard";
    public bool Wrap { get; init; } = true;
    /// <summary>Write a local CLI index for searchable HTML when no separate JSON export is requested.</summary>
    public bool Snapshot { get; init; } = true;
    public bool Preview { get; init; } = true;
    public int SidebarWidth { get; init; } = 260;
    public string[] Pages { get; init; } = ["tree", "index", "obsolete", "constants", "extensions", "attributes", "uses", "help"];
}

public sealed record DocumentationText
{
    public string? Overview { get; init; }
    public Dictionary<string,string> Projects { get; init; } = new();
    public Dictionary<string,string> Namespaces { get; init; } = new();
}
