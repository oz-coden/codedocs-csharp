using System.Text.Json;
using CodeDocs.Model;
using CodeDocs.Rendering;

internal static class ComparisonTests
{
    private const string Source = """
        using System;
        using System.Diagnostics.CodeAnalysis;
        namespace East { public class Token {} }
        namespace West { public class Token {} }
        namespace Demo
        {
            /// <summary>   </summary>
            public partial class Service
            {
                public East.Token Read() => new();
                public bool TryRead([NotNullWhen(true)] out string? text) { text = "x"; return true; }
                public string? Name { [Obsolete("old")] get; set; }
                [Obsolete("old")] public void Legacy() {}
                public void Take(East.Token token) {}
            }
            /// <summary>Range <c>[a,b)</c>.</summary>
            public partial class Service { public void Reset() {} }
            /// <summary>Requires a valid key.</summary>
            public partial class Service {}
            public class Box<T> where T : class, new() {}
        }
        """;

    private static (ApiSnapshot Json, ApiSnapshot Brotli) Open(
        SolutionDocument doc, string scratch, string name, Action<bool, string> check)
    {
        check(doc.State == AnalysisState.Success, string.Join("\n", doc.Diagnostics));
        var directory = Path.Combine(scratch, name);
        JsonRenderer.Render(doc, directory);
        var html = directory + "-html";
        HtmlRenderer.Render(doc, new BuildOptions { Input = "Fixture.csproj", Output = html, Formats = ["html"] }, html);
        return (ApiSnapshot.Open(directory), ApiSnapshot.Open(html));
    }

    internal static void Verify(Func<string,SolutionDocument> analyze, Action<bool,string> check, string scratch)
    {
        (ApiSnapshot Json, ApiSnapshot Brotli) Build(string text, string name) => Open(analyze(text), scratch, name, check);

        var old = Build(Source, "contract-old");
        var updated = Build(Source.Replace("East.Token Read", "West.Token Read")
            .Replace("NotNullWhen(true)", "NotNullWhen(false)").Replace("\"old\"", "\"new\"")
            .Replace("class, new()", "class"), "contract-new");
        var diff = old.Json.Diff(updated.Json);
        check(diff.Total == 5 && diff.Json == old.Brotli.Diff(updated.Brotli).Json, diff.Text);
        check(old.Json.Diff(old.Brotli).Total == 0 && updated.Json.Diff(old.Json).Total == 5, "Inconsistent comparison");
        check(diff.Text.Contains("East.Token → West.Token") && diff.Text.Contains("NotNullWhenAttribute") &&
            diff.Text.Contains("PropertyGet") && diff.Text.Contains("\"old\"") && diff.Text.Contains("\"new\""), diff.Text);

        using var result = JsonDocument.Parse(diff.Json);
        foreach (var change in result.RootElement.GetProperty("results").EnumerateArray())
        {
            var before = change.GetProperty("before").GetProperty("contract");
            var after = change.GetProperty("after").GetProperty("contract");
            check(change.GetProperty("change").GetString() == "changed" && before.GetRawText() != after.GetRawText(),
                "The changed field must be visible on both sides: " + change);
        }
        var page = old.Json.Diff(updated.Brotli, offset:1, limit:1);
        using var slice = JsonDocument.Parse(page.Json);
        check(page.Total == 5 && slice.RootElement.GetProperty("results").EnumerateArray().Single().GetRawText() ==
            result.RootElement.GetProperty("results")[1].GetRawText(), page.Text);
        check(old.Json.Show("Demo.Service.TryRead").Text.Contains("NotNullWhenAttribute") &&
            old.Brotli.Show("Demo.Service.Name").Text.Contains("PropertyGet"), "Missing targeted attributes");
        var context = old.Json.Show("Demo.Service.Reset").Text;
        check(context.Contains("Range [a,b). Requires a valid key.") &&
            old.Json.Search("kind:class name:Service documented:false").Total == 0, context);

        var extended = Build(Source.Replace("public void Reset() {}",
            "public void Reset() {} public void Take(West.Token other) {}"), "contract-overloads");
        using var export = JsonDocument.Parse(File.ReadAllText(Path.Combine(scratch, "contract-overloads", "api.json")));
        var types = export.RootElement.GetProperty("types").EnumerateArray().ToArray();
        var members = types.Single(t => t.GetProperty("name").GetString() == "Service").GetProperty("members").EnumerateArray();
        var qualified = members.Where(m => m.GetProperty("usesQualifiedNames").GetBoolean()).ToArray();
        check(qualified.Length == 2 && qualified.All(m => m.GetProperty("name").GetString() == "Take"),
            "Only ambiguous overloads should be marked in the JSON export.");

        var additions = old.Json.Diff(extended.Brotli);
        check(additions.Total == 1 && additions.Text.StartsWith("added ", StringComparison.Ordinal),
            "Disambiguating an existing sibling must not change its contract: " + additions.Text);
        var overloads = extended.Json.Search("name:Take");
        check(overloads.Total == 2 && overloads.Text.Contains("Take(East.Token token)") &&
            overloads.Text.Contains("Take(West.Token other)") && overloads.Json == extended.Brotli.Search("name:Take").Json,
            overloads.Text);
        check(extended.Json.Search("param:Token").Total == 2 && extended.Json.Search("param:East.Token").Total == 1,
            "Qualified rendering must preserve short-name search.");
        check(old.Json.Show("Demo.Service.Take").Text.Contains("Take(Token token)"), "Unambiguous names should remain short.");
    }

    internal static void Projection(Func<string, SolutionDocument> analyze, Action<bool, string> check, string scratch)
    {
        const string source = """
            using System;
            namespace Demo;
            [AttributeUsage(AttributeTargets.All)] public class MarkAttribute : Attribute {}
            [Mark] public class Annotated
            {
                public int this[int key, string format = " {value}"] => key;
            }
            public class Container<[Mark] T> {}
            public delegate void Callback([Mark] int n);
            public enum Status : byte { Ok }
            public enum DefaultStatus { Ok }
            """;
        var doc = analyze(source);
        var old = Open(doc, scratch, "projection", check);
        var marker = doc.Types.Single(t => t.Name == "MarkAttribute").Id;
        var annotated = doc.Types.Single(t => t.Name == "Annotated");
        var indexer = annotated.Members.Single(m => m.Category == "Indexers");
        check(string.Concat(indexer.Declaration.Select(part => part.Text)).Contains("\" {value}\"] { get; }"),
            "A brace in a default parameter must not truncate an indexer declaration.");
        check(annotated.Relationships.Count(r => r.Kind == "Attribute") == 1,
            "One declared attribute should not result in two relationships.");
        var uses = old.Json.Uses("Demo.MarkAttribute", implicitMembers: false);
        check(uses.Total == 3 && uses.Text.Contains("Callback") && uses.Text.Contains("Container") &&
            uses.Json == old.Brotli.Uses("Demo.MarkAttribute", implicitMembers: false).Json, uses.Text);

        using var outline = new StringWriter();
        OutlineRenderer.Write(doc, new(null, null, null, null, false) { Json = true }, outline);
        using var inspected = JsonDocument.Parse(outline.ToString());
        foreach (var item in inspected.RootElement.GetProperty("results").EnumerateArray())
        {
            var id = item.GetProperty("id").GetString()!;
            using var shown = JsonDocument.Parse(old.Json.Show(id).Json);
            var references = item.GetProperty("references").EnumerateArray().Select(r => r.GetString()).ToArray();
            var saved = shown.RootElement.GetProperty("detail").GetProperty("references");
            check(references.SequenceEqual(saved.EnumerateArray().Select(r => r.GetString())), id);
            if (id == annotated.Id) check(references.SequenceEqual([marker]), "Attribute missing from inspect.");
        }

        var wide = Open(analyze(source.Replace("Status : byte", "Status : long")), scratch, "projection-wide", check);
        var storage = old.Json.Diff(wide.Json);
        check(storage.Total == 1 && storage.Text.Contains("enumUnderlyingType: System.Byte → System.Int64") &&
            storage.Json == old.Brotli.Diff(wide.Brotli).Json, storage.Text);
        check(doc.Types.Single(t => t.Name == "DefaultStatus").EnumUnderlyingType?.QualifiedName == "System.Int32",
            "Enum default storage must be recorded even when the declaration omits it.");
        var legacy = System.Text.Json.Nodes.JsonNode.Parse(JsonRenderer.Serialize(doc))!;
        foreach (var type in legacy["types"]!.AsArray()) type!.AsObject().Remove("enumUnderlyingType");
        var path = Path.Combine(scratch, "legacy.json");
        File.WriteAllText(path, legacy.ToJsonString());
        check(old.Json.Diff(ApiSnapshot.Open(path)).Total == 0, "Missing storage data caused a false positive.");
    }
}
