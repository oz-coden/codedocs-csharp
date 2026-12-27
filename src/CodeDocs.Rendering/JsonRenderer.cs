using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using CodeDocs.Model;

namespace CodeDocs.Rendering;

internal static class JsonVersions
{
    public const int Api = 1;
    public const int Query = 1;
}

/// <summary>Serializes the semantic model without presentation-specific transformations.</summary>
public static class JsonRenderer
{
    private static readonly JsonSerializerOptions Options = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        // The embedded v1 definitions are the export list, including optional fields on new writers.
        using var stream = typeof(JsonRenderer).Assembly.GetManifestResourceStream("api-v1.schema.json")
            ?? throw new InvalidOperationException("Missing embedded API schema.");
        using var schema = JsonDocument.Parse(stream);
        var fields = schema.RootElement.GetProperty("$defs").EnumerateObject().ToDictionary(
            def => def.Name,
            def => def.Value.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal),
            StringComparer.Ordinal);
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            if (info.Kind != JsonTypeInfoKind.Object || info.Type.Assembly != typeof(SymbolDocument).Assembly) return;
            if (!fields.TryGetValue(info.Type.Name, out var allowed))
                throw new InvalidOperationException($"Missing API schema definition for {info.Type.Name}.");
            for (var i = info.Properties.Count - 1; i >= 0; i--)
                if (!allowed.Contains(info.Properties[i].Name)) info.Properties.RemoveAt(i);
            if (info.Properties.Count != allowed.Count)
                throw new InvalidOperationException($"The exported fields of {info.Type.Name} do not match the API schema.");
        });
        return new()
        {
            TypeInfoResolver = resolver, WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
            Converters = { new JsonStringEnumConverter() }
        };
    }

    /// <summary>Returns a versioned JSON export of the visible API, diagnostics and analysis settings.</summary>
    public static string Serialize(SolutionDocument document) => JsonSerializer.Serialize(new
    {
        SchemaVersion = JsonVersions.Api, document.Name, document.Input, document.ToolVersion, document.State, document.Visibility, document.Framework, document.Configuration,
        document.Projects, document.Namespaces, document.Types, document.Diagnostics
    }, Options);

    /// <summary>Writes api.json for offline queries and structured consumers.</summary>
    public static void Render(SolutionDocument document, string directory) =>
        RenderOutput.Write(directory, "api.json", Serialize(document));
}
