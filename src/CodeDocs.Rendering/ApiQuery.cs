using System.Text.RegularExpressions;

namespace CodeDocs.Rendering;

/// <summary>Reports invalid API search syntax before writing an outline.</summary>
public sealed class QueryException(string message) : Exception(message);

// Keep in sync with Web/query.js and scripts/search_cases.json.
internal sealed class ApiQuery
{
    private sealed record Token(string Field, string Value, int Position);
    private static readonly Regex Lexer = new("""\G\s*(?:([a-zA-Z]+):)?((?:AND|OR|NOT)(?=\()|/(?:\\.|[^/\\])*/i?|"[^"]*"|[^\s()"/:]+\([^()]*\)|[^\s()"/:]+|[()])""",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
    private static readonly Regex Words = new("[A-Z]+(?=[A-Z][a-z]|$)|[A-Z]?[a-z]+", RegexOptions.CultureInvariant);
    private readonly List<Token> tokens = [];
    private readonly Func<SearchEntry,int> score;
    private readonly string source;
    private int index;

    internal ApiQuery(string input)
    {
        source = input.Trim();
        if (source.Length > 2048) throw new QueryException("Query limit: 2048 characters.");
        for (var at = 0; at < source.Length;)
        {
            var m = Lexer.Match(source, at);
            if (!m.Success || tokens.Count >= 128) throw new QueryException("Invalid or excessive input at " + at);
            int end = at + m.Length;
            if (m.Groups[2].Value.StartsWith('/') && end < source.Length && !char.IsWhiteSpace(source[end]) && source[end] != ')')
                throw new QueryException("Unsupported regex flags at " + end);
            tokens.Add(new(m.Groups[1].Value.ToLowerInvariant(),m.Groups[2].Value,at));
            at += m.Length;
        }
        score = Or();
        if (index < tokens.Count) throw new QueryException("Unexpected token at " + Position);
    }

    internal int Score(SearchEntry entry) => score(entry);
    private int Position => index < tokens.Count ? tokens[index].Position : source.Length;
    private bool Is(string value) => index < tokens.Count && tokens[index].Field.Length == 0 && tokens[index].Value == value;

    private Func<SearchEntry,int> Or()
    {
        var terms = new List<Func<SearchEntry,int>> { And() };
        while (Is("OR")) { index++; terms.Add(And()); }
        return terms.Count == 1 ? terms[0] : entry => terms.Max(f => f(entry));
    }

    private Func<SearchEntry,int> And()
    {
        var terms = new List<Func<SearchEntry,int>> { Atom() };
        while (index < tokens.Count && !Is("OR") && !Is(")"))
        {
            if (Is("AND")) index++;
            terms.Add(Atom());
        }
        if (terms.Count == 1) return terms[0];
        return entry =>
        {
            int total = 0;
            foreach (var term in terms)
            {
                int hit = term(entry);
                if (hit == 0) return 0;
                total += hit;
            }
            return total;
        };
    }

    private Func<SearchEntry,int> Atom()
    {
        if (Is("NOT"))
        {
            index++;
            var child = Atom();
            return entry => child(entry) == 0 ? 1 : 0;
        }
        if (Is("("))
        {
            index++;
            var clause = Or();
            if (!Is(")")) throw new QueryException("Expected ) at " + Position);
            index++;
            return clause;
        }
        if (index >= tokens.Count || Is("OR") || Is("AND") || Is(")"))
            throw new QueryException("Expected term at " + Position);
        return Term(tokens[index++]);
    }

    private static bool Abbreviation(string name, string term)
    {
        if (!term.All(char.IsAsciiLetter)) return false;
        var pos = 0;
        foreach (Match word in Words.Matches(name))
        {
            var start = pos;
            foreach (var c in word.Value)
            {
                if (char.ToUpperInvariant(term[pos]) != char.ToUpperInvariant(c)) break;
                if (++pos == term.Length) return true;
            }
            if (start == pos) break;
        }
        return false;
    }

    private static Regex Pattern(Token t)
    {
        var raw = t.Value[1..t.Value.LastIndexOf('/')];
        if (raw.Length > 256 || Regex.IsMatch(raw,@"\(\?|\\[1-9kpPuUxX]|\{\d{4}"))
            throw new QueryException("Unsupported regex at " + t.Position);
        try
        {
            var flags = RegexOptions.NonBacktracking | RegexOptions.CultureInvariant;
            if (t.Value.EndsWith('i')) flags |= RegexOptions.IgnoreCase;
            return new(raw,flags,TimeSpan.FromMilliseconds(150));
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException)
        {
            throw new QueryException($"Invalid regex at {t.Position}: {e.Message}");
        }
    }

    private static Func<SearchEntry,int> Term(Token t)
    {
        var q = t.Value.StartsWith('"') ? t.Value[1..^1] : t.Value;
        if (q.Length == 0) throw new QueryException("Empty term at " + t.Position);
        var regex = t.Value.StartsWith('/') ? Pattern(t) : null;
        const StringComparison ignore = StringComparison.OrdinalIgnoreCase;
        bool Contains(string value) => regex?.IsMatch(value) ?? value.Contains(q,ignore);
        bool Equal(string value) => regex?.IsMatch(value) ?? value.Equals(q,ignore);
        if (t.Field == "")
            return e =>
            {
                var prefix = e.Scope == "" ? "" : e.Scope + ".";
                if (regex == null)
                {
                    if (Equal(e.Name)) return 7;
                    if (Equal(prefix + e.Name)) return 6;
                    if (e.Name.StartsWith(q,ignore)) return 5;
                    if (Abbreviation(e.Name,q)) return 4;
                }
                if (Contains(e.Name) || Contains(prefix + e.Name)) return 3;
                if (Contains(e.Signature) || e.Call != "" && (Contains(e.Call) || Contains(prefix + e.Call))) return 2;
                return Contains(e.Summary) ? 1 : 0;
            };

        if (regex == null && t.Field is "static" or "async" or "obsolete" or "implicit" or "generated" or "documented" && !bool.TryParse(q,out _))
            throw new QueryException("Expected true or false at " + t.Position);
        bool Flag(bool? value) => value.HasValue && Equal(value.Value ? "true" : "false");
        bool TypeMatches(string? value) => !string.IsNullOrEmpty(value) && Equal(value);
        Func<SearchEntry,bool> match = t.Field switch
        {
            "name" => e => Contains(e.Name), "summary" => e => Contains(e.Summary),
            "signature" => e => Contains(e.Signature), "scope" => e => Contains(e.Scope),
            "project" => e => Contains(e.Project), "namespace" => e => Contains(e.Namespace),
            "kind" => e => Equal(e.Kind), "returns" => e => TypeMatches(e.Returns) || TypeMatches(e.FullReturns),
            "param" => e => e.Param?.Any(TypeMatches) == true || e.FullParam?.Any(TypeMatches) == true,
            "extends" => e => TypeMatches(e.Extends) || TypeMatches(e.FullExtends),
            "implements" => e => e.Implements?.Any(TypeMatches) == true || e.FullImplements?.Any(TypeMatches) == true, "attribute" => e => e.Attribute?.Any(Contains) == true,
            "static" => e => Flag(e.Static), "async" => e => Flag(e.Async),
            "obsolete" => e => Flag(e.Obsolete), "documented" => e => Flag(e.HasSummary),
            "implicit" => e => Flag(e.Implicit), "generated" => e => Flag(e.Generated),
            _ => throw new QueryException($"Unknown field at {t.Position}: {t.Field}")
        };
        return e => match(e) ? 1 : 0;
    }
}
