using CodeDocs.Model;
using static CodeDocs.Rendering.DocumentationContent;

namespace CodeDocs.Rendering;

public sealed record OutlineQuery(string? Project, string? Namespace, string? Type, string? Member, bool TypesOnly)
{
    public bool HasFilter => Project != null || Namespace != null || Type != null || Member != null;
}

public static class OutlineRenderer
{
    public static int Write(SolutionDocument document, OutlineQuery query, TextWriter output, CancellationToken cancellationToken = default)
    {
        var projects = document.Projects.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var count = 0;

        foreach (var type in document.Types)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var project = projects[type.ProjectId];
            var name = type.Namespace.Length == 0 ? type.Name : type.Namespace + "." + type.Name;
            if (query.Project != null && query.Project != project.Name && query.Project != project.File) continue;
            if (query.Namespace != null && query.Namespace != type.Namespace) continue;
            if (query.Type != null && query.Type != type.Name && query.Type != name) continue;
            if (query.Member != null && !type.Members.Any(m => m.Name == query.Member)) continue;
            if (count++ == 0 && document.State == AnalysisState.Partial) output.WriteLine("WARNING: incomplete compilation");
            output.WriteLine($"[{project.File} | {project.Name}] {name}");
            Print(type);
            if (!query.TypesOnly)
                foreach (var group in Presentation.MemberGroups(type))
                    foreach (var member in group.Members)
                        if (query.Member == null || query.Member == member.Name) Print(member);
        }
        return count;

        void Print(SymbolDocument symbol)
        {
            var summary = Summary(symbol.Documentation).ReplaceLineEndings(" ");
            output.WriteLine((symbol is TypeDocument ? "  " : "    ") + Presentation.Signature(symbol).ReplaceLineEndings(" ") +
                (summary.Length == 0 ? "" : " // " + summary));
        }
    }
}
