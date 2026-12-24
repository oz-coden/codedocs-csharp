using System.Net;
using System.Text.RegularExpressions;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("CodeDocs.Tests")]

namespace CodeDocs.Cli;

internal static partial class OutputValidator
{
    [GeneratedRegex("href=\"([^\"]+)\"")]
    private static partial Regex HtmlLinks();

    // Match only the index, page and fragment forms emitted by MarkdownRenderer.
    [GeneratedRegex(@"(?<!\\)\]\(((?:\.\./)?(?:README\.md|(?:namespaces|types)/s-[a-f0-9]+\.md)(?:#s-[a-f0-9]+)?|#s-[a-f0-9]+)\)")]
    private static partial Regex MarkdownLinks();

    private static IEnumerable<string> Links(string file)
    {
        if (file.EndsWith(".html", StringComparison.Ordinal))
        {
            foreach (Match match in HtmlLinks().Matches(File.ReadAllText(file)))
                yield return WebUtility.HtmlDecode(match.Groups[1].Value);
            yield break;
        }
        int fence = 0;
        foreach (var line in File.ReadLines(file))
        {
            var trimmed = line.TrimStart();
            int ticks = trimmed.Length - trimmed.TrimStart('`').Length;
            if (ticks >= 3)
            {
                if (fence == 0) fence = ticks;
                else if (ticks >= fence && trimmed.Length == ticks) fence = 0;
                continue;
            }
            if (fence != 0) continue;
            foreach (Match match in MarkdownLinks().Matches(line))
                yield return match.Groups[1].Value;
        }
    }

    public static void Validate(string directory)
    {
        var anchors = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(path => Path.GetExtension(path) is ".html" or ".md"))
        {
            foreach (var url in Links(file))
            {
                if (Uri.TryCreate(url, UriKind.Absolute, out _)) continue;
                var parts = url.Split('#', 2);
                var target = parts[0].Length == 0 ? file : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, parts[0]));
                if (!File.Exists(target)) throw new IOException("Generated output has a missing link target: " + url);
                if (parts.Length < 2 || parts[1].Length == 0) continue;
                if (!anchors.TryGetValue(target, out var ids))
                    anchors[target] = ids = Regex.Matches(File.ReadAllText(target), "id=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
                if (!ids.Contains(parts[1])) throw new IOException("Generated output has a missing anchor: " + url);
            }
        }
    }
}
