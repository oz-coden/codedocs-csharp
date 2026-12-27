using System.Globalization;
using CodeDocs.Rendering;

namespace CodeDocs.Cli;

internal static class SnapshotCommands
{
    internal static bool Supports(string command) => command is "search" or "show" or "uses" or "coverage" or "diff" or "mcp";

    internal static async Task<int> RunAsync(string[] args, string root, TextWriter output, CancellationToken token)
    {
        var command = args[0];
        var positional = new List<string>();
        int offset = 0, limit = 20;
        bool? mode = command == "coverage" ? false : null;
        bool json = false, listMissing = false;
        for (int i = 1; i < args.Length; i++)
        {
            string Value() => ++i < args.Length ? args[i] : throw new QueryException("Missing option value.");
            int Number(int min) => int.TryParse(Value(),NumberStyles.None,CultureInfo.InvariantCulture,out var n) && n >= min
                ? n : throw new QueryException("Invalid page size or offset.");
            switch (args[i])
            {
                case "--missing" when command == "coverage": listMissing = true; break;
                case "--json" when command != "mcp": json = true; break;
                case "--implicit" when command != "mcp": mode = Configuration.ParseImplicit(Value()); break;
                case "--limit" when command is not ("mcp" or "coverage"): limit = Number(1); break;
                case "--offset" when command is not ("mcp" or "coverage"): offset = Number(0); break;
                default:
                    if (args[i].StartsWith('-')) throw new QueryException("Unknown option: " + args[i]);
                    positional.Add(args[i]);
                    break;
            }
        }
        int expected = command is "coverage" or "mcp" ? 1 : 2;
        if (positional.Count != expected || positional.Any(string.IsNullOrWhiteSpace))
            throw new QueryException("Expected a snapshot and the required arguments. See codedocs " + command + " --help.");
        token.ThrowIfCancellationRequested();
        ApiSnapshot Open(string path) => ApiSnapshot.Open(Path.GetFullPath(path,root));
        var index = Open(positional[0]);
        if (command == "mcp")
        {
            await McpServer.ServeAsync(index, Console.In, output, token);
            return 0;
        }
        var updated = command == "diff" ? Open(positional[1]) : null;
        var result = command switch
        {
            "search" => index.Search(positional[1],offset,limit,mode),
            "show" => index.Show(positional[1],offset,limit,mode),
            "uses" => index.Uses(positional[1],offset,limit,mode),
            "coverage" => index.Coverage(mode,listMissing),
            "diff" => index.Diff(updated!,offset,limit,mode),
            _ => throw new QueryException("Unknown command.")
        };
        token.ThrowIfCancellationRequested();
        await output.WriteLineAsync(json ? result.Json : result.Text);
        return index.Incomplete || updated?.Incomplete == true ? 2 : 0;
    }
}
