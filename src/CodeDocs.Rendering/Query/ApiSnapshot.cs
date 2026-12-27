using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CodeDocs.Model;

namespace CodeDocs.Rendering;

/// <summary>A page from a stored snapshot. Total is the number of matches before paging.</summary>
/// <param name="Text">Human-readable output for the selected page.</param>
/// <param name="Json">JSON response including snapshot metadata and result rows.</param>
/// <param name="Total">Matching results before offset and limit are applied.</param>
public sealed record QueryPage(string Text, string Json, int Total);

/// <summary>Read-only, offline access to one saved API. Opening a snapshot never invokes MSBuild.</summary>
public sealed class ApiSnapshot
{
    private readonly SavedIndex data;
    private readonly Dictionary<string,IndexItem> byId;
    private readonly ILookup<string,IndexItem> byType;
    private readonly ILookup<string,(IndexItem Source,string Kind)> incoming;

    private ApiSnapshot(SavedIndex data)
    {
        if (data.State is not ("Success" or "Partial") || data.Items.Any(i => i is null || string.IsNullOrEmpty(i.Id) ||
                i.TypeId == null || i.Search?.Name == null || i.Search.Summary == null || i.Contract == null || i.Targets == null || i.Documentation == null ||
                i.Targets.Any(r => r?.Id == null)))
            throw new QueryException("Invalid snapshot data.");
        this.data = data;
        byId = new(StringComparer.Ordinal);
        foreach (var item in data.Items)
            if (!byId.TryAdd(item.Id,item)) throw new QueryException("Duplicate snapshot ID: " + item.Id);
        if (data.Items.Any(i => !byId.TryGetValue(i.TypeId,out var owner) || owner.Id != owner.TypeId))
            throw new QueryException("Unknown type in snapshot.");
        byType = data.Items.Where(i => i.Id != i.TypeId).ToLookup(i => i.TypeId, StringComparer.Ordinal);
        incoming = data.Items.SelectMany(i => i.Targets.Select(t => (t.Id, Source:i, t.Kind)))
            .ToLookup(x => x.Id, x => (x.Source,x.Kind), StringComparer.Ordinal);
    }

    /// <summary>Open a build directory, api.json or lookup.json.br. Throws QueryException for unsupported snapshots.</summary>
    public static ApiSnapshot Open(string path) => new(SnapshotStore.Load(path));

    /// <summary>True when the saved compilation had errors. Missing declarations may affect counts and comparisons.</summary>
    public bool Incomplete => data.State == "Partial";

    private IndexItem Resolve(string key)
    {
        if (byId.TryGetValue(key,out var exact)) return exact;
        var results = data.Items.Where(i => (i.Id == i.TypeId ? i.Type : i.Type + "." + i.Search.Name) == key ||
            (key.StartsWith("s-", StringComparison.Ordinal) && StableId.Anchor(i.Id) == key)).Take(2).ToArray();
        return results.Length switch
        {
            1 => results[0],
            0 => throw new QueryException("No matching declaration. Use search to obtain a symbol ID."),
            _ => throw new QueryException("Ambiguous declaration. Use the exact ID from search.")
        };
    }

    private static bool Include(IndexItem item, bool? mode) => mode is null || item.Search.Implicit == mode;
    private sealed record SymbolBrief(string Id, string TypeId, string Type, string Project, string Name, string RawName,
        string Kind, string Signature, string Summary, bool? IsImplicitlyDeclared, bool? Generated)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Dictionary<string,string?>? Contract { get; init; }
    }

    private static SymbolBrief Brief(IndexItem item) => new(item.Id, item.TypeId, item.Type, item.ProjectFile,
        item.Search.Name, item.RawName, item.Search.Kind, item.Search.Signature, item.Search.Summary,
        item.Search.Implicit, item.Search.Generated);
    private static string Line(IndexItem item) => item.Search.Signature + (item.Search.HasSummary ? " // " + item.Search.Summary : "")
        + "\n  " + item.Id;
    private QueryPage Page<T>(string command, IEnumerable<T> source, int offset, int limit, Func<T,object> project, Func<T,string> format,
        object? detail = null, string? heading = null, bool partialComparison = false)
    {
        if (offset < 0 || limit < 1) throw new QueryException("Expected a nonnegative offset and positive limit.");
        var page = new List<T>();
        var total = 0;
        foreach (var hit in source)
            if (total++ >= offset && page.Count < limit) page.Add(hit);
        var partial = Incomplete || partialComparison;
        var json = JsonSerializer.Serialize(new
        {
            schemaVersion = JsonVersions.Query, command, state = partial ? "Partial" : "Success", data.Input, data.Visibility, data.Framework,
            data.Configuration, data.Producer, total, offset, detail, results = page.Select(project)
        }, SnapshotStore.Json);
        var text = new StringBuilder();
        if (partial) text.AppendLine("WARNING: incomplete compilation");
        if (heading != null) text.AppendLine(heading);
        foreach (var item in page) text.AppendLine(format(item));
        if (total > page.Count || heading == null) text.AppendLine($"{total} results, offset {offset}");
        return new(text.ToString().TrimEnd(), json, total);
    }

    /// <summary>Rank matching declarations using the same expression grammar as inspect. The default page contains 20 results.</summary>
    public QueryPage Search(string expression, int offset = 0, int limit = 20, bool? implicitMembers = null)
    {
        var match = string.IsNullOrWhiteSpace(expression) ? null : new ApiQuery(expression);
        var items = data.Items.Where(i => Include(i,implicitMembers));
        if (match != null) items = items.Select(i => (Item:i, Score:match.Score(i.Search)))
            .Where(x => x.Score > 0).OrderByDescending(x => x.Score).Select(x => x.Item);
        return Page("search",items,offset,limit,Brief,Line);
    }

    /// <summary>Read one exact ID or unambiguous qualified name, with documentation, declaring type, outgoing references and a page of members.</summary>
    public QueryPage Show(string id, int offset = 0, int limit = 20, bool? implicitMembers = null)
    {
        var hit = Resolve(id);
        var owner = hit.Id == hit.TypeId ? null : byId[hit.TypeId];
        var refs = hit.Targets.Select(t => t.Id).Distinct(StringComparer.Ordinal).Where(byId.ContainsKey).ToArray();
        var detail = new
        {
            symbol = Brief(hit), declaringType = owner == null ? null : Brief(owner),
            hit.Accessibility, hit.Modifiers, hit.Parameters, hit.Search.Returns,
            hit.Search.FullReturns, hit.Constraints, hit.Attributes, hit.Documentation, references = refs
        };
        var title = new StringBuilder();
        if (owner != null)
        {
            title.Append("Declaring type ").Append(owner.Type);
            if (owner.Search.HasSummary) title.Append(" // ").Append(owner.Search.Summary);
            title.AppendLine();
        }
        title.Append(Line(hit));
        foreach (var note in hit.Documentation.Where(n => n.Section != "summary"))
            title.Append('\n').Append(note.Section).Append(' ').Append(note.Name).Append(": ").Append(note.Text);
        foreach (var attr in hit.Attributes) title.Append("\nAttribute: ").Append(attr);
        foreach (var reference in refs) title.Append("\n→ ").Append(reference);
        return Page("show",byType[hit.Id].Where(i => Include(i,implicitMembers)), offset,limit,Brief,Line,detail,title.ToString());
    }

    /// <summary>Find distinct declarations that reference the target. Reasons cover signatures, type relationships and documentation.</summary>
    public QueryPage Uses(string id, int offset = 0, int limit = 20, bool? implicitMembers = null)
    {
        var target = Resolve(id);
        var items = incoming[target.Id].Where(x => Include(x.Source,implicitMembers))
            .GroupBy(x => x.Source.Id, StringComparer.Ordinal)
            .Select(g => (Item:g.First().Source, Reasons:g.Select(x => x.Kind).Distinct().Order(StringComparer.Ordinal).ToArray()));
        return Page("uses",items,offset,limit, x => new { symbol = Brief(x.Item), x.Reasons },
            x => "[" + string.Join(", ",x.Reasons) + "] " + Line(x.Item), Brief(target));
    }

    /// <summary>Count nonempty XML summaries by kind. Implicit members are excluded by default.</summary>
    /// <param name="implicitMembers">False excludes implicit declarations, true selects only them, null includes both.</param>
    /// <param name="listMissing">Append all declarations without a resolved summary to the report.</param>
    public QueryPage Coverage(bool? implicitMembers = false, bool listMissing = false)
    {
        var items = data.Items.Where(i => Include(i,implicitMembers)).ToArray();
        var groups = items.GroupBy(i => i.Search.Kind).OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new { kind = g.Key, documented = g.Count(i => i.Search.HasSummary), count = g.Count() });
        var n = items.Count(i => i.Search.HasSummary);
        var missing = listMissing ? items.Where(i => !i.Search.HasSummary).ToArray() : null;
        object detail = missing == null ? new { documented = n, count = items.Length }
            : new { documented = n, count = items.Length, missing = missing.Select(Brief) };
        var page = Page("coverage",groups,0,int.MaxValue,g => g,g => $"{g.kind} {g.documented}/{g.count}",
            detail, $"XML summaries {n}/{items.Length}");
        if (missing == null) return page;
        var report = new StringBuilder(page.Text).AppendLine().Append($"Missing XML summaries ({missing.Length})");
        foreach (var group in missing.GroupBy(i => i.TypeId, StringComparer.Ordinal))
        {
            var owner = byId[group.Key];
            report.AppendLine().Append($"[{owner.ProjectFile}] {owner.Type}");
            foreach (var item in group) report.AppendLine().Append(Line(item));
        }
        return page with { Text = report.ToString() };
    }

    /// <summary>Compare declaration IDs and their API contracts. This does not classify binary compatibility.</summary>
    public QueryPage Diff(ApiSnapshot newer, int offset = 0, int limit = 20, bool? implicitMembers = null)
    {
        var changes = SnapshotDiff.Compare(byId, newer.byId).Where(x => Include(x.After ?? x.Before!, implicitMembers));
        static SymbolBrief? Side(IndexItem? item, string[] fields) => item == null ? null : Brief(item) with
        {
            Contract = fields.Length == 0 ? null : fields.ToDictionary(key => key, key => item.Contract.GetValueOrDefault(key), StringComparer.Ordinal)
        };
        return Page("diff", changes, offset, limit,
            x => new { x.Id, x.Change, before = Side(x.Before, x.Fields), after = Side(x.After, x.Fields) },
            x => x.Text(),
            new { newer = newer.data.Input, newerVisibility = newer.data.Visibility, newerFramework = newer.data.Framework,
                newerConfiguration = newer.data.Configuration }, partialComparison:newer.Incomplete);
    }
}
