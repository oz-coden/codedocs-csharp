using System.Text;

namespace CodeDocs.Rendering;

internal sealed record SnapshotDiff(string Id, string Change, IndexItem? Before, IndexItem? After, string[] Fields)
{
    public static IEnumerable<SnapshotDiff> Compare(Dictionary<string,IndexItem> before, Dictionary<string,IndexItem> after)
    {
        foreach (var id in before.Keys.Union(after.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var a = before.GetValueOrDefault(id);
            var b = after.GetValueOrDefault(id);
            if (a == null || b == null)
            {
                yield return new(id, a == null ? "added" : "removed", a, b, []);
                continue;
            }

            var fields = a.Contract.Keys.Union(b.Contract.Keys, StringComparer.Ordinal)
                .Where(key => a.Contract.GetValueOrDefault(key) != b.Contract.GetValueOrDefault(key))
                .Order(StringComparer.Ordinal).ToArray();
            if (fields.Length != 0) yield return new(id, "changed", a, b, fields);
        }
    }

    public string Text()
    {
        var text = new StringBuilder(Change).Append(' ').Append(Id);
        if (Before == null || After == null)
            return text.Append("\n  ").Append((After ?? Before!).Search.Signature).ToString();

        text.Append("\n  ").Append(Before.Search.Signature);
        if (After.Search.Signature != Before.Search.Signature) text.Append(" → ").Append(After.Search.Signature);
        foreach (var key in Fields)
            text.Append("\n  ").Append(key).Append(": ").Append(Before.Contract.GetValueOrDefault(key) ?? "—")
                .Append(" → ").Append(After.Contract.GetValueOrDefault(key) ?? "—");
        return text.ToString();
    }
}
