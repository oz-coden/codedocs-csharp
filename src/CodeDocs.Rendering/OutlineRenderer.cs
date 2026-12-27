using System.Text.Json;
using CodeDocs.Model;
using static CodeDocs.Rendering.DocumentationContent;

namespace CodeDocs.Rendering;

public sealed record OutlineQuery(string? Project, string? Namespace, string? Type, string? Member, bool TypesOnly)
{
    public string? Text { get; init; }
    public string? Id { get; init; }
    public int Offset { get; init; }
    public int? Limit { get; init; }
    /// <summary>True selects compiler-synthesized declarations. False excludes them. Null includes both.</summary>
    public bool? Implicit { get; init; }
    public bool Json { get; init; }
    public bool HasFilter => Project != null || Namespace != null || Type != null || Member != null || Text != null || Id != null;
}

public static class OutlineRenderer
{
    private sealed record Hit(ProjectDocument Project, TypeDocument Owner, string QualifiedName, SymbolDocument Symbol)
    {
        public string Signature => Presentation.Signature(Symbol).ReplaceLineEndings(" ");
        public string Description => Summary(Symbol.Documentation).ReplaceLineEndings(" ");

    }

    private static IEnumerable<Hit> Ranked(SolutionDocument document, OutlineQuery query, CancellationToken token)
    {
        var hits = Select(document, query, token).Where(h => (query.Id == null || query.Id == h.Symbol.Id) &&
            (query.Implicit == null || query.Implicit == h.Symbol.IsImplicitlyDeclared));
        if (query.Text is null) return hits;
        var matcher = new ApiQuery(query.Text);
        return hits.Select(h => (Hit: h, Score: matcher.Score(SearchEntry.Create(h.Project, h.Owner, h.Symbol))))
            .Where(x => x.Score > 0).OrderByDescending(x => x.Score).Select(x => x.Hit);
    }

    private static IEnumerable<Hit> Select(SolutionDocument document, OutlineQuery query, CancellationToken token)
    {
        var projects = document.Projects.ToDictionary(p => p.Id, StringComparer.Ordinal);
        foreach (var type in document.Types)
        {
            token.ThrowIfCancellationRequested();
            var project = projects[type.ProjectId];
            var name = type.Namespace.Length == 0 ? type.Name : type.Namespace + "." + type.Name;
            if (query.Project != null && query.Project != project.Name && query.Project != project.File) continue;
            if (query.Namespace != null && query.Namespace != type.Namespace) continue;
            if (query.Type != null && query.Type != type.Name && query.Type != name) continue;
            if (query.TypesOnly)
            {
                if (query.Member == null || type.Members.Any(m => m.Name == query.Member || (m.Category == "Constructors" && type.Name == query.Member)))
                    yield return new(project, type, name, type);
                continue;
            }
            if (query.Member == null) yield return new(project, type, name, type);
            foreach (var group in Presentation.MemberGroups(type))
                foreach (var member in group.Members)
                {
                    token.ThrowIfCancellationRequested();
                    if (query.Member == null || query.Member == member.Name || (member.Category == "Constructors" && type.Name == query.Member))
                        yield return new(project, type, name, member);
                }
        }
    }

    public static int Write(SolutionDocument document, OutlineQuery query, TextWriter output, CancellationToken cancellationToken = default)
    {
        var total = 0;
        var written = 0;
        var page = new List<Hit>();
        string? owner = null;
        foreach (var hit in Ranked(document, query, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (total++ < query.Offset || written >= (query.Limit ?? int.MaxValue)) continue;
            if (query.Json) page.Add(hit);
            else
            {
                if (written == 0 && document.State == AnalysisState.Partial) output.WriteLine("WARNING: incomplete compilation");
                if (owner != hit.Owner.Id)
                {
                    owner = hit.Owner.Id;
                    output.WriteLine($"[{hit.Project.File} | {hit.Project.Name}] {hit.QualifiedName}");
                }
                var indent = hit.Symbol is TypeDocument ? "  " : "    ";
                var description = hit.Description;
                output.WriteLine(indent + hit.Signature + (description.Length == 0 ? "" : " // " + description));
            }
            written++;
        }
        if (query.Json)
        {
            cancellationToken.ThrowIfCancellationRequested();
            output.WriteLine(JsonSerializer.Serialize(new
            {
                schemaVersion = 1, state = document.State.ToString(), total, offset = query.Offset,
                results = page.Select(h => new
                {
                    id = h.Symbol.Id, name = SearchEntry.Create(h.Project, h.Owner, h.Symbol).Name, rawName = h.Symbol.Name, project = h.Project.File,
                    type = h.QualifiedName, typeId = h.Owner.Id,
                    kind = SymbolKinds.Singular(h.Symbol is MemberDocument member ? SymbolKinds.Category(member) : h.Owner.Kind),
                    isImplicitlyDeclared = h.Symbol.IsImplicitlyDeclared, generated = h.Symbol.Declarations.Any(d => d.Generated),
                    signature = h.Signature, summary = h.Description,
                    references = h.Symbol.Declaration.Select(p => p.TargetId)
                        .Concat(h.Symbol.Documentation.References.Values)
                        .OfType<string>().Where(id => id != h.Symbol.Id).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
                })
            }));
        }
        return total;
    }
}
