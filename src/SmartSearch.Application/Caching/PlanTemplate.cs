using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SmartSearch.Application.Caching;

/// <summary>
/// Turns a plan into a reusable template and back.
///
/// Build: every user-supplied literal in the plan's arguments that came from the question (the name, an id) is replaced by
/// { "$param": 1, "as": "string" }. A literal that is just a known word from the question (a status like "completed") stays.
/// A literal that came from NOWHERE in the question (a date the model computed from "last month", a limit it chose) makes the
/// plan not cacheable, because it would silently be wrong the next time.
///
/// Instantiate: the new question's values are put into the placeholders, by position.
/// The result must still go through the normal plan validator and executor.
/// </summary>
public static class PlanTemplate
{
    public const string ParamKey = "$param";

    /// <param name="argContainers">The objects of the plan that hold arguments, e.g. steps[*].args.</param>
    /// <returns>The template JSON, or null when the plan is not safe to cache.</returns>
    public static string? TryBuild(JsonNode plan, MaskedQuery question, Func<JsonNode, IEnumerable<JsonObject>> argContainers)
    {
        var clone = plan.DeepClone();
        var keptWords = new HashSet<string>(question.Words, StringComparer.OrdinalIgnoreCase);
        var ok = true;

        JsonNode? Convert(JsonNode? node)
        {
            switch (node)
            {
                case null:
                    return null;
                case JsonObject reference when reference.ContainsKey("$item") || reference.ContainsKey(ParamKey):
                    return reference.DeepClone();
                case JsonObject obj:
                    var copy = new JsonObject();
                    foreach (var pair in obj) copy[pair.Key] = Convert(pair.Value);
                    return copy;
                case JsonArray array:
                    var items = new JsonArray();
                    foreach (var item in array) items.Add(Convert(item));
                    return items;
                case JsonValue val:
                    if (val.TryGetValue<string>(out var raw))
                    {
                        var s = raw ?? "";
                        var at = IndexOf(question.Values, s);
                        if (at >= 0) return Param(at, "string");
                        if (keptWords.Contains(s.Trim())) return val.DeepClone();
                        ok = false;
                        return null;
                    }
                    if (val.TryGetValue<bool>(out _)) return val.DeepClone();
                    var at2 = IndexOf(question.Values, val.ToJsonString());
                    if (at2 >= 0) return Param(at2, "number");
                    ok = false;
                    return null;
                default:
                    ok = false;
                    return null;
            }
        }

        foreach (var container in argContainers(clone).ToList())
        {
            foreach (var key in container.Select(p => p.Key).ToList())
                container[key] = Convert(container[key]);
        }

        return ok ? clone.ToJsonString() : null;
    }

    /// <returns>The plan with the new question's values filled in, or null when they do not fit (wrong count, not a number).</returns>
    public static JsonNode? Instantiate(string templateJson, IReadOnlyList<string> values)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(templateJson); }
        catch (JsonException) { return null; }
        if (root is null) return null;

        var ok = true;

        JsonNode? Bind(JsonObject placeholder)
        {
            var index = placeholder[ParamKey]?.GetValue<int>() - 1 ?? -1;
            if (index < 0 || index >= values.Count) { ok = false; return null; }
            var value = values[index];
            if (placeholder["as"]?.GetValue<string>() == "number")
            {
                if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole)) return JsonValue.Create(whole);
                if (decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) return JsonValue.Create(number);
                ok = false;
                return null;
            }
            return JsonValue.Create(value);
        }

        JsonNode? Walk(JsonNode? node)
        {
            switch (node)
            {
                case null:
                    return null;
                case JsonObject placeholder when placeholder.ContainsKey(ParamKey):
                    return Bind(placeholder);
                case JsonObject obj:
                    var copy = new JsonObject();
                    foreach (var pair in obj) copy[pair.Key] = Walk(pair.Value);
                    return copy;
                case JsonArray array:
                    var items = new JsonArray();
                    foreach (var item in array) items.Add(Walk(item));
                    return items;
                default:
                    return node.DeepClone();
            }
        }

        var result = Walk(root);
        return ok ? result : null;
    }

    private static JsonObject Param(int index, string kind) => new() { [ParamKey] = index + 1, ["as"] = kind };

    private static int IndexOf(IReadOnlyList<string> values, string text)
    {
        var wanted = text.Trim();
        for (var i = 0; i < values.Count; i++)
            if (string.Equals(values[i], wanted, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
}
