using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;

namespace SmartSearch.Application.ApiPlanning;

/// <summary>
/// One API the AI may plan with. This is the contract the model sees (names and meaning only)
/// and the validator / executor enforce. The model never sees real responses.
/// </summary>
public sealed class ApiToolDefinition
{
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";

    /// <summary>What one row describes, e.g. "Client". Used as the default name of attached data ("client").</summary>
    public string Entity { get; init; } = "";

    /// <summary>Only tools with SideEffects = false can ever appear in a plan (read-only APIs).</summary>
    public bool SideEffects { get; init; }

    /// <summary>Permission the signed-in user needs, checked per tool before the plan runs. Null = none.</summary>
    public string? RequiredPermission { get; init; }

    /// <summary>Dot path to the rows inside the response, e.g. "data.items". Null = the response itself.</summary>
    public string? RowsPath { get; init; }

    /// <summary>
    /// What to tell the user when this tool's lookup finds too many matches, e.g. "the full name or MRN".
    /// Empty = "the full name".
    /// </summary>
    public string NarrowHint { get; init; } = "";

    public List<ApiToolParam> Params { get; init; } = [];

    /// <summary>Named values a row exposes. The model refers to these names, never to raw JSON paths.</summary>
    public Dictionary<string, ApiToolOutput> Outputs { get; init; } = new();
}

public sealed class ApiToolParam
{
    public string Name { get; init; } = "";
    /// <summary>string | long | number | bool | date (date is sent as an ISO string).</summary>
    public string Type { get; init; } = "string";
    public bool Required { get; init; }
    public string Description { get; init; } = "";

    /// <summary>
    /// "search_clients.clientId": this value cannot be known up front and must come from that tool's output.
    /// Used to give the model a precise repair hint when it forgets the lookup step.
    /// </summary>
    public string? ResolvableBy { get; init; }
}

public sealed class ApiToolOutput
{
    /// <summary>Dot path relative to ONE row, e.g. "id" or "name.full".</summary>
    public string Path { get; init; } = "";
    public string Description { get; init; } = "";

    /// <summary>Short label used when the value is shown as a detail, e.g. "MRN" gives "MRN 100245". Empty = value only.</summary>
    public string Label { get; init; } = "";

    /// <summary>Only displayable outputs can be attached to result rows (never SSN, note text, ...).</summary>
    public bool Displayable { get; init; }
}

public sealed class ApiToolRegistry
{
    private readonly Dictionary<string, ApiToolDefinition> _tools;

    public ApiToolRegistry(IEnumerable<ApiToolDefinition> tools)
    {
        _tools = tools.ToDictionary(t => t.Name, StringComparer.Ordinal);
    }

    public IEnumerable<ApiToolDefinition> All => _tools.Values;

    public bool TryGet(string name, [NotNullWhen(true)] out ApiToolDefinition? tool) =>
        _tools.TryGetValue(name, out tool);

    public ApiToolDefinition Get(string name) =>
        _tools.TryGetValue(name, out var tool) ? tool : throw new InvalidOperationException($"Unknown tool '{name}'.");
}

/// <summary>Reads rows and named outputs out of API responses with simple dot paths.</summary>
internal static class ApiRows
{
    public static JsonNode? Path(JsonNode? node, string? path)
    {
        if (string.IsNullOrEmpty(path)) return node;
        var current = node;
        foreach (var part in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (current is not JsonObject obj || !obj.TryGetPropertyValue(part, out var next)) return null;
            current = next;
        }
        return current;
    }

    public static List<JsonNode> Extract(ApiToolDefinition tool, JsonNode? response)
    {
        var rows = new List<JsonNode>();
        var node = Path(response, tool.RowsPath);
        if (node is JsonArray array)
        {
            foreach (var item in array)
            {
                if (item is not null) rows.Add(item);
            }
        }
        else if (node is not null)
        {
            rows.Add(node);
        }
        return rows;
    }

    public static JsonNode? Output(ApiToolDefinition tool, JsonNode row, string outputName)
    {
        return tool.Outputs.TryGetValue(outputName, out var output) ? Path(row, output.Path) : null;
    }
}
