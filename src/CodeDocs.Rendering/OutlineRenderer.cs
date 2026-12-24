using CodeDocs.Model;
using static CodeDocs.Rendering.DocumentationContent;

namespace CodeDocs.Rendering;

public static class OutlineRenderer
{
    public static int Write(SolutionDocument document, BuildOptions options, TextWriter output, CancellationToken cancellationToken = default)
    {
        var projects = document.Projects.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var count = 0;
        if (document.State == AnalysisState.Partial) output.WriteLine("WARNING: incomplete compilation");
        foreach (var type in document.Types)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var project = projects[type.ProjectId];
            var name = type.Namespace.Length == 0 ? type.Name : type.Namespace + "." + type.Name;
            if (options.Project != null && options.Project != project.Name && options.Project != project.File) continue;
            if (options.Namespace != null && options.Namespace != type.Namespace) continue;
            if (options.Type != null && options.Type != type.Name && options.Type != name) continue;
            count++;
            output.WriteLine($"[{project.File} | {project.Name}] {name}");
            Print(type);
            if (!options.TypesOnly)
                foreach (var group in Presentation.MemberGroups(type))
                    foreach (var member in group.Members) Print(member);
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
