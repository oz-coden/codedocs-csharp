using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using CodeDocs.Model;

namespace CodeDocs.Rendering;

internal sealed record Target(string Id, string Kind);
internal sealed record ParameterInfo(string Name, string Type, string FullType, string Modifier, string? DefaultValue, bool IsOptional, bool IsParams);
internal sealed record Note(string Section, string? Name, string Text);
internal sealed record IndexItem(string Id, string TypeId, string Type, string ProjectFile, string RawName,
    SearchEntry Search, string Accessibility, string[] Modifiers, ParameterInfo[] Parameters, string[] Constraints,
    string[] Attributes, Note[] Documentation, Target[] Targets, Dictionary<string,string> Contract)
{
    public static IndexItem Create(ProjectDocument project, TypeDocument owner, SymbolDocument symbol)
    {
        var member = symbol as MemberDocument ?? owner.DelegateSignature;
        var notes = DocumentationContent.Parse(symbol.Documentation)?.Elements()
            .Where(e => DocumentationContent.Sections.Contains(e.Name.LocalName))
            .Select(e => new Note(e.Name.LocalName, e.Attribute("name")?.Value ?? e.Attribute("cref")?.Value,
                string.Concat(e.Nodes().Select(DocumentationContent.SummaryText)).Trim())).ToArray() ?? [];
        var targets = DeclarationReferences.From(symbol).Select(r => new Target(r.Id, r.Kind))
            .Concat(symbol.Documentation.References.Values.Select(id => new Target(id, "Documentation")))
            .Concat(symbol.Declaration.Where(p => p.TargetId != null).Select(p => new Target(p.TargetId!, "Declaration")))
            .Where(r => r.Id != symbol.Id).Distinct().OrderBy(r => r.Id, StringComparer.Ordinal).ThenBy(r => r.Kind, StringComparer.Ordinal);
        var (contract, attributes) = ApiContract.Create(symbol);
        return new(symbol.Id, owner.Id, SearchEntry.Qualified(owner), project.File, symbol.Name,
            SearchEntry.Create(project, owner, symbol), symbol.Accessibility, symbol.Modifiers.ToArray(),
            member?.Parameters.Select(p => new ParameterInfo(p.Name, p.Type.Display, ApiContract.TypeName(p.Type), p.RefKind, p.DefaultValue, p.IsOptional, p.IsParams)).ToArray() ?? [],
            (member?.ExtensionTypeParameters ?? []).Concat(symbol.GenericParameters).SelectMany(g => g.ConstraintItems.Select(c => g.Name + " : " + c)).ToArray(),
            attributes, notes, targets.ToArray(), contract);
    }
}

internal sealed record SavedIndex(int IndexVersion, string Input, string State, string? Visibility,
    string? Framework, string? Configuration, string Producer, IndexItem[] Items)
{
    internal const int CurrentVersion = 2;
    internal static SavedIndex Create(SolutionDocument doc)
    {
        var projects = doc.Projects.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var items = doc.Types.SelectMany(t => Presentation.MemberGroups(t).SelectMany(g => g.Members)
            .Cast<SymbolDocument>().Prepend(t).Select(s => IndexItem.Create(projects[t.ProjectId], t, s))).ToArray();
        return new(CurrentVersion, doc.Input, doc.State.ToString(), doc.Visibility?.ToString(), doc.Framework, doc.Configuration, doc.ToolVersion, items);
    }
}

internal static class SnapshotStore
{
    private static readonly string[] Collections = ["projects", "namespaces", "types", "diagnostics"];
    private static readonly string[] Metadata = ["name", "input", "toolVersion"];
    internal const string Asset = "assets/lookup.json.br";
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    internal static void Save(string directory, SolutionDocument document)
    {
        using var file = File.Create(Path.Combine(directory, Asset));
        using var output = new BrotliStream(file, CompressionLevel.Fastest);
        JsonSerializer.Serialize(output, SavedIndex.Create(document), Json);
    }

    internal static SavedIndex Load(string path)
    {
        if (Directory.Exists(path))
        {
            var candidates = new[] { "api.json", "json/api.json", Asset, "html/" + Asset };
            path = candidates.Select(file => Path.Combine(path, file)).FirstOrDefault(File.Exists)
                ?? throw new QueryException("No snapshot found. Build with --format json or enable HTML search and snapshot output.");
        }
        if (!File.Exists(path)) throw new QueryException("Snapshot does not exist: " + path);
        try
        {
            using var file = File.OpenRead(path);
            if (path.EndsWith(".br", StringComparison.OrdinalIgnoreCase))
            {
                using var stream = new BrotliStream(file, CompressionMode.Decompress);
                var saved = JsonSerializer.Deserialize<SavedIndex>(stream, Json);
                if (saved is not { IndexVersion: SavedIndex.CurrentVersion, Items: not null })
                    throw new QueryException("Unsupported snapshot index. Rebuild the HTML with this version or open api.json.");
                return saved;
            }
            using var value = JsonDocument.Parse(file);
            if (value.RootElement.ValueKind != JsonValueKind.Object ||
                !value.RootElement.TryGetProperty("schemaVersion", out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int code) || code != JsonVersions.Api ||
                !value.RootElement.TryGetProperty("state", out var state) || state.ValueKind != JsonValueKind.String ||
                state.GetString() is not ("Success" or "Partial") ||
                !Collections.All(k => value.RootElement.TryGetProperty(k, out var entries) && entries.ValueKind == JsonValueKind.Array) ||
                !Metadata.All(k => value.RootElement.TryGetProperty(k, out var field) && field.ValueKind == JsonValueKind.String))
                throw new QueryException("Expected a CodeDocs api.json with schemaVersion 1.");
            var doc = value.Deserialize<SolutionDocument>(Json) ?? throw new QueryException("Empty snapshot.");
            return SavedIndex.Create(doc);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidDataException or
            ArgumentException or InvalidOperationException or NullReferenceException)
        {
            throw new QueryException("Invalid snapshot: " + ex.Message);
        }
    }
}
