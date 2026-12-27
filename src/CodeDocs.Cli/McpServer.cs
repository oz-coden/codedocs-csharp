using System.Text.Json;
using CodeDocs.Rendering;

namespace CodeDocs.Cli;

// The caller chooses a single snapshot before the connection starts.
// No tool parameters can select a path, start MSBuild or publish output.
internal static class McpServer
{
    private const string Version = "2025-06-18";

    private static object Tool(string name, string description, string key)
    {
        var properties = new Dictionary<string,object>
        {
            [key] = new { type = "string", minLength = 1 },
            ["offset"] = new { type = "integer", minimum = 0 },
            ["limit"] = new { type = "integer", minimum = 1, maximum = 100 },
            ["includeImplicit"] = new { type = "boolean", @default = false }
        };
        return new { name, description, inputSchema = new { type = "object", properties, required = new[] { key }, additionalProperties = false },
            annotations = new { readOnlyHint = true, openWorldHint = false } };
    }

    private static object Call(ApiSnapshot api, JsonElement parameters)
    {
        var name = parameters.GetProperty("name").GetString();
        if (name is not ("search" or "show" or "uses")) throw new ArgumentException("Unknown tool.");
        var args = parameters.GetProperty("arguments");
        var key = name == "search" ? "query" : "id";
        foreach (var property in args.EnumerateObject())
            if (property.Name != key && property.Name is not ("offset" or "limit" or "includeImplicit"))
                throw new ArgumentException("Invalid argument.");
        var text = args.GetProperty(key).GetString();
        int offset = args.TryGetProperty("offset",out var o) ? o.GetInt32() : 0;
        int limit = args.TryGetProperty("limit",out var l) ? l.GetInt32() : 20;
        bool? mode = args.TryGetProperty("includeImplicit",out var flag) && flag.GetBoolean() ? null : false;
        if (string.IsNullOrWhiteSpace(text) || offset < 0 || limit is < 1 or > 100)
            throw new ArgumentException("Invalid query or page.");
        try
        {
            var result = name switch
            {
                "search" => api.Search(text,offset,limit,mode),
                "show" => api.Show(text,offset,limit,mode),
                _ => api.Uses(text,offset,limit,mode)
            };
            return new { content = new[] { new { type = "text", text = result.Json } } };
        }
        catch (Exception e) when (e is QueryException or System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            return new { isError = true, content = new[] { new { type = "text", text = e.Message } } };
        }
    }

    internal static async Task ServeAsync(ApiSnapshot api, TextReader input, TextWriter output, CancellationToken token)
    {
        bool initialized = false, ready = false;
        while (await input.ReadLineAsync(token) is { } line)
        {
            object? id = null;
            object Error(int code, string message) => new { jsonrpc = "2.0", id, error = new { code, message } };
            object Ok(object result) => new { jsonrpc = "2.0", id, result };
            object? Handle()
            {
                var request = JsonSerializer.Deserialize<JsonElement>(line);
                if (request.ValueKind != JsonValueKind.Object || !request.TryGetProperty("jsonrpc", out var v) ||
                    v.ValueKind != JsonValueKind.String || v.GetString() != "2.0" ||
                    !request.TryGetProperty("method", out var m) || m.ValueKind != JsonValueKind.String)
                    return Error(-32600,"Invalid Request");
                var method = m.GetString();
                if (!request.TryGetProperty("id",out var key))
                {
                    if (method == "notifications/initialized" && initialized) ready = true;
                    return null;
                }
                if (key.ValueKind is not (JsonValueKind.String or JsonValueKind.Number)) return Error(-32600,"Invalid id");
                id = key;
                if (method == "ping") return Ok(new {});
                if (method == "initialize")
                {
                    if (initialized) return Error(-32600,"Already initialized");
                    var version = request.GetProperty("params").GetProperty("protocolVersion").GetString();
                    if (string.IsNullOrWhiteSpace(version)) return Error(-32602,"Invalid protocol version");
                    initialized = true;
                    return Ok(new { protocolVersion = Version, capabilities = new { tools = new { listChanged = false } },
                        serverInfo = new { name = "codedocs-csharp", version = CodeDocs.Model.ProductInfo.Version } });
                }
                if (!ready) return Error(-32002,"Server not initialized");
                return method switch
                {
                    "tools/list" => Ok(new { tools = new[] {
                        Tool("search","Search names and signatures. Try kind:method param:int or documented:false for missing XML summaries. Get exact ids for show and uses.","query"),
                        Tool("show","Read a declaration by exact id. Members include the declaring type and its summary. Types include a page of members.","id"),
                        Tool("uses","Find declarations referencing this id. Method bodies are not inspected.","id")
                    }}),
                    "tools/call" => Ok(Call(api,request.GetProperty("params"))),
                    _ => Error(-32601,"Method not found")
                };
            }
            object? response;
            try { response = Handle(); }
            catch (JsonException) { response = Error(-32700,"Parse error"); }
            catch (Exception e) when (e is InvalidOperationException or KeyNotFoundException or ArgumentException or FormatException)
            { response = Error(-32602,"Invalid params"); }
            if (response == null) continue;
            await output.WriteLineAsync(JsonSerializer.Serialize(response));
            await output.FlushAsync(token);
        }
    }
}
