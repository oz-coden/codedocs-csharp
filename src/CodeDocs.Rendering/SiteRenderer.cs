using CodeDocs.Model;

namespace CodeDocs.Rendering;

/// <summary>Routes selected formats into their output directories. Replacement is owned by the caller.</summary>
public static class SiteRenderer
{
    private sealed record Format(Func<BuildOptions, string> Entry,
        Action<SolutionDocument, BuildOptions, string> Render);

    private static readonly Dictionary<string, Format> Formats = new(StringComparer.Ordinal)
    {
        ["html"] = new(_ => "index.html", HtmlRenderer.Render),
        ["markdown"] = new(o => o.SingleFile ? "api.md" : "README.md", MarkdownRenderer.Render),
        ["json"] = new(_ => "api.json", (doc, _, path) => JsonRenderer.Render(doc, path))
    };

    /// <summary>Checks an exact, lowercase format name.</summary>
    public static bool Supports(string? format) => format is not null && Formats.ContainsKey(format);

    /// <summary>Writes the requested formats below a destination and returns their entry file paths.</summary>
    /// <remarks>Use a fresh staging directory. The caller owns validation, cleanup and replacement.</remarks>
    public static IReadOnlyList<string> RenderSnapshot(SolutionDocument document, BuildOptions options,
        string destination, CancellationToken cancellationToken = default)
    {
        var entries = new List<string>();
        foreach (var name in options.Formats)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Formats.TryGetValue(name, out var format))
                throw new ArgumentException("Unsupported output format: " + name, nameof(options));
            var directory = options.Formats.Count > 1 ? Path.Combine(destination, name) : destination;
            format.Render(document, options, directory);
            entries.Add(Path.Combine(directory, format.Entry(options)));
        }
        cancellationToken.ThrowIfCancellationRequested();
        return entries;
    }
}
