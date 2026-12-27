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

    internal static void Verify(Func<string,SolutionDocument> analyze, Action<bool,string> check, string scratch)
    {
        (ApiSnapshot Json, ApiSnapshot Brotli) Build(string text, string name)
        {
            var doc = analyze(text);
            check(doc.State == AnalysisState.Success, string.Join("\n", doc.Diagnostics));
            var directory = Path.Combine(scratch, name);
            JsonRenderer.Render(doc, directory);
            var html = directory + "-html";
            HtmlRenderer.Render(doc, new BuildOptions { Input = "Fixture.csproj", Output = html, Formats = ["html"] }, html);
            return (ApiSnapshot.Open(directory), ApiSnapshot.Open(html));
        }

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
}
