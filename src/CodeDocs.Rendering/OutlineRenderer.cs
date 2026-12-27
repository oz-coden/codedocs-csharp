using System.Text.Json;
using CodeDocs.Model;
using static CodeDocs.Rendering.DocumentationContent;

namespace CodeDocs.Rendering;

/// <summary>Selects visible declarations. Project, namespace, type and member filters are exact and combine with AND.</summary>
/// <param name="Project">Exact project name or project path, or null for all projects.</param>
/// <param name="Namespace">Exact namespace, or null for all namespaces.</param>
/// <param name="Type">Type name, optionally namespace-qualified, or null for all types.</param>
/// <param name="Member">Exact member name across overloads, or null for all members.</param>
/// <param name="TypesOnly">Emit only matching types and suppress member rows.</param>
public sealed record OutlineQuery(string? Project, string? Namespace, string? Type, string? Member, bool TypesOnly)
{
    /// <summary>Optional structured query applied after exact filters.</summary>
    public string? Text { get; init; }
    /// <summary>Exact ID from an earlier search, including its project key and overload signature.</summary>
    public string? Id { get; init; }
    /// <summary>Number of matches to skip. Defaults to zero.</summary>
    public int Offset { get; init; }
    /// <summary>Maximum number of returned declarations. Null returns all remaining matches.</summary>
    public int? Limit { get; init; }
    /// <summary>True selects compiler-synthesized declarations. False excludes them. Null includes both.</summary>
    public bool? Implicit { get; init; }
    /// <summary>Emit a JSON page instead of a text outline.</summary>
    public bool Json { get; init; }
    /// <summary>True when an explicit selection restricts the result.</summary>
    public bool HasFilter => Project != null || Namespace != null || Type != null || Member != null || Text != null || Id != null;
}

/// <summary>Writes filtered live declarations without producing a documentation directory.</summary>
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
            var name = SearchEntry.Qualified(type);
            if (query.Project != null && query.Project != project.Name && query.Project != project.File) continue;
            if (query.Namespace != null && query.Namespace != type.Namespace) continue;
            if (query.Type != null && query.Type != type.Name && query.Type != name) continue;
            bool Matches(MemberDocument m) => query.Member == m.Name || query.Member == SearchEntry.DisplayName(type, m);
            if (query.TypesOnly)
            {
                if (query.Member == null || type.Members.Any(Matches)) yield return new(project, type, name, type);
                continue;
            }
            foreach (var symbol in Presentation.Declarations(type))
            {
                token.ThrowIfCancellationRequested();
                if (query.Member == null || symbol is MemberDocument member && Matches(member))
                    yield return new(project, type, name, symbol);
            }
        }
    }

    /// <summary>Writes the requested page to the supplied writer.</summary>
    /// <returns>Total matches before offset and limit. A page may be empty while this count is positive.</returns>
    /// <exception cref="QueryException">The search expression is invalid.</exception>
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
                    var context = hit.Symbol is MemberDocument ? Summary(hit.Owner.Documentation) : "";
                    output.WriteLine($"[{hit.Project.File} | {hit.Project.Name}] {hit.QualifiedName}" +
                        (context.Length == 0 ? "" : " // " + context));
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
            var summaries = page.Where(h => h.Symbol is MemberDocument).Select(h => h.Owner)
                .DistinctBy(t => t.Id).ToDictionary(t => t.Id, t => Summary(t.Documentation), StringComparer.Ordinal);
            output.WriteLine(JsonSerializer.Serialize(new
            {
                schemaVersion = JsonVersions.Query, command = "inspect", state = document.State.ToString(), total, offset = query.Offset,
                results = page.Select(h => new
                {
                    id = h.Symbol.Id, name = SearchEntry.DisplayName(h.Owner, h.Symbol), rawName = h.Symbol.Name, project = h.Project.File,
                    type = h.QualifiedName, typeId = h.Owner.Id,
                    declaringTypeSummary = h.Symbol is MemberDocument ? summaries[h.Owner.Id] : null,
                    kind = SymbolKinds.Key(h.Symbol),
                    isImplicitlyDeclared = h.Symbol.IsImplicitlyDeclared, generated = h.Symbol.Declarations.Any(d => d.Generated),
                    signature = h.Signature, summary = h.Description,
                    references = DeclarationReferences.ForQuery(h.Symbol).Select(r => r.Id).Distinct(StringComparer.Ordinal)
                })
            }));
        }
        return total;
    }
}
