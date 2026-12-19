using System.Text.RegularExpressions;

namespace SmartSearch.Application.Caching;

/// <summary>
/// The masked form of a question: known words stay, everything else becomes {}.
/// "transactions for John Smith" gives Text "transactions for {}" and Values ["John Smith"].
/// </summary>
public sealed record MaskedQuery(bool Cacheable, string Text, IReadOnlyList<string> Values, string? Reason)
{
    /// <summary>The kept words (no placeholders), in order.</summary>
    public IReadOnlyList<string> Words =>
        Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w != "{}").ToList();
}

/// <summary>
/// Removes patient-specific text from a question BEFORE it is embedded or stored.
///
/// It works from a whitelist, not a blacklist: only words in the vocabulary (common English plus your tool and field names)
/// survive. Names, ids, dates, free text, typos and anything unexpected are replaced, so a name can never reach the
/// cache just because a rule missed it. When in doubt, the question is simply not cached.
///
/// Known limits: a name that is also a vocabulary word, typed in lower case (e.g. "mark", "will"), is kept as a word.
/// Capitalised words after the first word are always treated as values. Keep names and example data out of the vocabulary.
/// </summary>
public sealed class QueryMasker(IReadOnlySet<string> vocabulary, PlanCacheOptions options)
{
    // quoted text | e-mail | word | number/id/date | any other single character
    private static readonly Regex Tokens = new(
        "\"[^\"]*\"|'[^']*'|[^\\s@]+@[^\\s@]+\\.[^\\s@]+|\\p{L}[\\p{L}'\u2019\\-]*|\\p{N}[\\p{L}\\p{N}\\-/.:]*|\\S",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public MaskedQuery Mask(string? question)
    {
        var q = (question ?? "").Trim();
        if (q.Length == 0) return NotCacheable("empty question");
        if (q.Length > options.MaxQuestionLength) return NotCacheable("question too long");

        var words = new List<string>();
        var values = new List<string>();
        var pending = new List<string>();      // adjacent unknown words that form one value ("John" "Smith")
        var tooLong = false;
        var first = true;

        void Flush()
        {
            if (pending.Count == 0) return;
            if (pending.Count > options.MaxValueWords) tooLong = true;
            values.Add(string.Join(' ', pending));
            words.Add("{}");
            pending.Clear();
        }

        void AddValue(string value)
        {
            Flush();
            values.Add(value);
            words.Add("{}");
        }

        foreach (Match m in Tokens.Matches(q))
        {
            var t = m.Value;

            if (t.Length >= 2 && ((t[0] == '"' && t[^1] == '"') || (t[0] == '\'' && t[^1] == '\'')))
            {
                var inner = t[1..^1].Trim();
                if (inner.Length > 0) AddValue(inner);
                first = false;
            }
            else if (t.Contains('@'))
            {
                AddValue(t);
                first = false;
            }
            else if (char.IsLetter(t[0]))
            {
                var text = StripPossessive(t);
                var lower = text.ToLowerInvariant();
                var acronym = text.Length > 1 && text.All(char.IsUpper);
                var forceValue = char.IsUpper(text[0]) && !first && !acronym;   // "Smith" in the middle of a sentence
                first = false;

                if (!forceValue && IsKnown(lower))
                {
                    Flush();
                    words.Add(lower);
                }
                else
                {
                    pending.Add(text);
                }
            }
            else if (char.IsNumber(t[0]))
            {
                var number = t.TrimEnd('.', ':', '-', '/');
                if (number.Length > 0) AddValue(number);
                first = false;
            }
            else
            {
                Flush();    // punctuation separates values
            }
        }

        Flush();

        if (tooLong) return NotCacheable("a value is too long to be a name or id");
        if (values.Count > options.MaxValues) return NotCacheable("too many values");
        if (!words.Any(w => w != "{}")) return NotCacheable("no known words");
        return new MaskedQuery(true, string.Join(' ', words), values, null);
    }

    private bool IsKnown(string lower)
    {
        if (vocabulary.Contains(lower)) return true;
        return lower.Contains('-') && lower.Split('-', StringSplitOptions.RemoveEmptyEntries).All(part => vocabulary.Contains(part));
    }

    private static string StripPossessive(string t) =>
        t.Length > 2 && (t.EndsWith("'s", StringComparison.OrdinalIgnoreCase) || t.EndsWith("\u2019s", StringComparison.OrdinalIgnoreCase))
            ? t[..^2]
            : t;

    private static MaskedQuery NotCacheable(string reason) => new(false, "", [], reason);
}
