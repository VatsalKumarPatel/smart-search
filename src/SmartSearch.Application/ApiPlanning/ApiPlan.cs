using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace SmartSearch.Application.ApiPlanning;

/// <summary>
/// The plan Bedrock produces when answering needs one or more API calls.
/// Bedrock only names tools and says how values flow between steps; it never sees responses.
///
/// "transactions for vatsal":
/// { "steps": [
///     { "id": "c", "tool": "search_clients",   "args": { "name": "vatsal" } },
///     { "id": "t", "tool": "get_transactions", "forEach": "c", "args": { "clientId": { "$item": "clientId" } } } ],
///   "output": [ { "title": "Transactions", "show": "t",
///                 "attach": { "from": "c", "as": "client", "fields": ["fullName", "mrn"] } } ] }
/// </summary>
public sealed class ApiPlan
{
    [JsonPropertyName("steps")]   public List<ApiPlanStep> Steps { get; set; } = [];
    [JsonPropertyName("output")]  public List<ApiPlanOutput> Output { get; set; } = [];

    /// <summary>Set instead of steps when the question is ambiguous; nothing is called.</summary>
    [JsonPropertyName("clarify")] public string? Clarify { get; set; }
}

public sealed class ApiPlanStep
{
    [JsonPropertyName("id")]      public string Id { get; set; } = "";
    [JsonPropertyName("tool")]    public string Tool { get; set; } = "";

    /// <summary>Id of an EARLIER step. This step then runs once per row of that step.</summary>
    [JsonPropertyName("forEach")] public string? ForEach { get; set; }

    /// <summary>Literal values, or { "$item": "outputName" } to read an output of the current forEach row.</summary>
    [JsonPropertyName("args")]    public Dictionary<string, JsonNode?> Args { get; set; } = new();
}

public sealed class ApiPlanOutput
{
    [JsonPropertyName("title")]  public string? Title { get; set; }

    /// <summary>Id of the step whose rows are shown.</summary>
    [JsonPropertyName("show")]   public string Show { get; set; } = "";

    /// <summary>Adds information from another step to every row (e.g. the client's name to each transaction).</summary>
    [JsonPropertyName("attach")] public ApiAttach? Attach { get; set; }
}

/// <summary>
/// Two ways to attach:
///   1. Provenance: the shown step ran forEach over <c>From</c>, so every row already knows its parent. No key needed.
///   2. Key join: <c>On</c> names an output that both steps expose (e.g. "clientId").
/// </summary>
public sealed class ApiAttach
{
    [JsonPropertyName("from")]   public string From { get; set; } = "";
    /// <summary>Property name on the result row, e.g. "client" gives row.client.fullName.</summary>
    [JsonPropertyName("as")]     public string As { get; set; } = "";
    [JsonPropertyName("on")]     public string? On { get; set; }
    [JsonPropertyName("fields")] public List<string> Fields { get; set; } = [];
}

public sealed class ApiPlanLimits
{
    public int MaxSteps { get; set; } = 6;
    /// <summary>
    /// Guard rail: the most rows a forEach step may fan out over (for example 5 matching clients).
    /// If the lookup step returns MORE than this, nothing is fanned out: the user is asked to be more precise.
    /// </summary>
    public int MaxForEach { get; set; } = 5;
    /// <summary>How many matches are offered to the user to choose from when a lookup is too broad.</summary>
    public int MaxSuggestions { get; set; } = 5;
    public int MaxConcurrency { get; set; } = 4;
    public int MaxRowsPerCall { get; set; } = 25;
    public int MaxTotalRows { get; set; } = 100;
    public TimeSpan CallTimeout { get; set; } = TimeSpan.FromSeconds(15);
}
