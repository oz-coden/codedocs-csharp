using System.Text;
using System.Text.RegularExpressions;
using CodeDocs.Model;
using static CodeDocs.Rendering.HtmlMarkup;

namespace CodeDocs.Rendering;

// Only a safe Markdown subset is accepted. Unresolved names stay plain text.
internal sealed class HtmlNotes(ApiCatalog api, DocumentationText notes)
{
    private readonly ILookup<string,string> names = api.Symbols.SelectMany(x =>
    {
        var type = Qualified(x.Owner);
        var entry = api.Entries[x.Symbol.Id];
        string[] aliases = x.Symbol is TypeDocument
            ? [type, x.Symbol.Name, x.Symbol.DocumentationId]
            : [type + "." + entry.Name, x.Owner.Name + "." + entry.Name, x.Symbol.DocumentationId, type + "." + entry.Call];
        return aliases.Distinct().Select(name => (name, x.Symbol.Id));
    }).ToLookup(x => x.name, x => x.Id, StringComparer.Ordinal);

    private static string First(string? text) => text?.Split('\n', StringSplitOptions.RemoveEmptyEntries)
        .Select(l => l.Trim().TrimStart('#',' ')).FirstOrDefault(l => l.Length > 0) ?? "";
    private string? FileText(ProjectDocument p) => notes.Projects.GetValueOrDefault(p.File) ?? notes.Projects.GetValueOrDefault(p.Name);
    internal string Description(ProjectDocument p)
    {
        if (FileText(p) is { } text) return First(text);
        var description = p.Attributes.FirstOrDefault(a => a.Type is { Name: "AssemblyDescriptionAttribute", Namespace: "System.Reflection" })
            ?.ConstructorValues.FirstOrDefault()?.Value as string;
        return description is null or "Package Description" ? "" : description;
    }
    internal string Project(ProjectDocument p, string prefix) => FileText(p) is { } text ? Markdown(text, prefix)
        : Description(p) is { Length: > 0 } description ? "<p>" + E(description) + "</p>" : "";
    internal string NamespaceSummary(string ns) => First(notes.Namespaces.GetValueOrDefault(ns));
    internal string Namespace(string ns) => notes.Namespaces.TryGetValue(ns,out var text) ? Markdown(text,"../") : "";

    private static readonly Regex Inline = new(@"`[^`]+`|\{@link [^}]+\}|\*\*[^*]+\*\*|\[[^\]]+\]\(https?://[^\s)]+\)", RegexOptions.NonBacktracking);
    internal string Markdown(string markdown, string prefix)
    {
        string Format(string line)
        {
            var output = new StringBuilder();
            int pos = 0;
            foreach (Match m in Inline.Matches(line))
            {
                output.Append(E(line[pos..m.Index]));
                var token = m.Value;
                if (token.StartsWith("{@link ",StringComparison.Ordinal))
                {
                    var name = token[7..^1].Trim();
                    var hits = names[name].Take(2).ToArray();
                    output.Append(Linked(name, hits.Length == 1 ? api.Links.Resolve(hits[0], prefix) : null));
                }
                else if (token[0] == '[')
                {
                    var split = token.IndexOf("](",StringComparison.Ordinal);
                    output.Append(Linked(token[1..split],token[(split+2)..^1]));
                }
                else if (token[0] == '*') output.Append("<strong>" + E(token[2..^2]) + "</strong>");
                else output.Append("<code>" + E(token[1..^1]) + "</code>");
                pos = m.Index + m.Length;
            }
            return output.Append(E(line[pos..])).ToString();
        }
        var b = new StringBuilder("<div class=\"notes\">");
        bool code = false, list = false;
        foreach (var line in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            var item = line.StartsWith("- ", StringComparison.Ordinal);
            if (list && !item) { b.Append("</ul>"); list = false; }
            if (line.StartsWith("```",StringComparison.Ordinal)) { b.Append(code ? "</code></pre>" : "<pre><code>"); code = !code; }
            else if (code) b.Append(E(line)).Append('\n');
            else if (item)
            {
                if (!list) b.Append("<ul>");
                list = true;
                b.Append("<li>" + Format(line[2..]) + "</li>");
            }
            else if (line.StartsWith('#')) b.Append("<h3>" + Format(line.TrimStart('#',' ')) + "</h3>");
            else if (line.Trim().Length != 0) b.Append("<p>" + Format(line) + "</p>");
        }
        if (list) b.Append("</ul>");
        if (code) b.Append("</code></pre>");
        return b.Append("</div>").ToString();
    }
}
