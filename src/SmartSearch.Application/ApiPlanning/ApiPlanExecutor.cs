using System.Text.Json.Nodes;

namespace SmartSearch.Application.ApiPlanning;

/// <summary>
/// Calls one API as the signed-in user (their token, their permissions) and returns the parsed response.
/// Infrastructure implements this with HttpClient; tests use a fake.
/// </summary>
public interface IApiToolInvoker
{
    Task<JsonNode?> InvokeAsync(string tool, IReadOnlyDictionary<string, JsonNode?> args, CancellationToken ct);
}

public sealed class ExecutedOutput
{
    public string? Title { get; init; }
    /// <summary>Entity of the shown rows, e.g. "Transaction"; lets the UI pick a descriptor.</summary>
    public string Entity { get; init; } = "";
    /// <summary>The API's own row, plus the attached data under the plan's "as" name (e.g. row.client.fullName).</summary>
    public List<JsonObject> Rows { get; init; } = [];
    public bool Truncated { get; init; }
}

public sealed class ApiPlanResult
{
    public List<ExecutedOutput> Outputs { get; init; } = [];
    /// <summary>Things the user should know, e.g. "Limited to the first 10 clients".</summary>
    public List<string> Notes { get; init; } = [];
    /// <summary>Calls that failed or timed out. The other results are still returned.</summary>
    public List<string> Errors { get; init; } = [];
    public bool IsPartial => Errors.Count > 0;
}

/// <summary>
/// Runs a VALIDATED plan: independent steps in parallel, forEach steps fanned out with limits,
/// rows remembering the row that caused them (provenance), then the merge. The model is not involved.
/// </summary>
public sealed class ApiPlanExecutor(ApiToolRegistry registry, IApiToolInvoker invoker, ApiPlanLimits limits, Action<ApiToolDefinition, Exception>? onError = null)
{
    private sealed record StepRow(JsonNode Data, StepRow? Parent);

    private sealed class StepOutcome(string stepId, ApiToolDefinition tool)
    {
        public string StepId { get; } = stepId;
        public ApiToolDefinition Tool { get; } = tool;
        public List<StepRow> Rows { get; } = [];
        public List<string> Notes { get; } = [];
        public List<string> Errors { get; } = [];
    }

    private sealed record CallResult(List<JsonNode> Rows, string? Error);

    public async Task<ApiPlanResult> ExecuteAsync(ApiPlan plan, CancellationToken ct)
    {
        var results = new Dictionary<string, StepOutcome>(StringComparer.Ordinal);
        var notes = new List<string>();
        var errors = new List<string>();

        var levels = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var step in plan.Steps)
            levels[step.Id] = step.ForEach is null ? 0 : levels[step.ForEach] + 1;

        foreach (var level in plan.Steps.GroupBy(s => levels[s.Id]).OrderBy(g => g.Key))
        {
            var outcomes = await Task.WhenAll(level.Select(s => RunStepAsync(s, results, ct)));
            foreach (var outcome in outcomes)
            {
                results[outcome.StepId] = outcome;
                notes.AddRange(outcome.Notes);
                errors.AddRange(outcome.Errors);
            }
        }

        var outputs = new List<ExecutedOutput>();
        foreach (var output in plan.Output)
            outputs.Add(Assemble(plan, output, results, notes));

        return new ApiPlanResult { Outputs = outputs, Notes = notes, Errors = errors };
    }

    // ------------------------------------------------------------------ steps

    private async Task<StepOutcome> RunStepAsync(ApiPlanStep step, IReadOnlyDictionary<string, StepOutcome> results, CancellationToken ct)
    {
        var tool = registry.Get(step.Tool);
        var outcome = new StepOutcome(step.Id, tool);

        if (step.ForEach is null)
        {
            var call = await CallAsync(tool, ResolveArgs(step, null, null), tool.Name, ct);
            if (call.Error is not null) outcome.Errors.Add(call.Error);
            outcome.Rows.AddRange(call.Rows.Select(r => new StepRow(r, null)));
            return outcome;
        }

        var parent = results[step.ForEach];
        var parents = parent.Rows;
        if (parents.Count == 0)
        {
            outcome.Notes.Add($"{parent.Tool.Name} returned no results, so {tool.Name} was not called.");
            return outcome;
        }
        if (parents.Count > limits.MaxForEach)
        {
            outcome.Notes.Add($"Showing the first {limits.MaxForEach} of {parents.Count} {EntityName(parent.Tool)} results. Narrow the search to see others.");
            parents = parents.Take(limits.MaxForEach).ToList();
        }

        using var gate = new SemaphoreSlim(Math.Max(1, limits.MaxConcurrency));
        var calls = parents.Select(async p =>
        {
            await gate.WaitAsync(ct);
            try
            {
                return await CallAsync(tool, ResolveArgs(step, parent.Tool, p), Describe(parent.Tool, p), ct);
            }
            finally
            {
                gate.Release();
            }
        }).ToList();
        var done = await Task.WhenAll(calls);

        for (var i = 0; i < done.Length; i++)
        {
            if (done[i].Error is not null) outcome.Errors.Add(done[i].Error!);
            foreach (var row in done[i].Rows) outcome.Rows.Add(new StepRow(row, parents[i]));
        }
        return outcome;
    }

    private async Task<CallResult> CallAsync(ApiToolDefinition tool, IReadOnlyDictionary<string, JsonNode?> args, string label, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(limits.CallTimeout);
        try
        {
            var response = await invoker.InvokeAsync(tool.Name, args, timeout.Token);
            return new CallResult(ApiRows.Extract(tool, response).Take(limits.MaxRowsPerCall).ToList(), null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new CallResult([], $"{tool.Name} timed out for {label}.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            onError?.Invoke(tool, ex);   // log details server-side; the user only sees a short message
            return new CallResult([], $"{tool.Name} failed for {label}.");
        }
    }

    private static Dictionary<string, JsonNode?> ResolveArgs(ApiPlanStep step, ApiToolDefinition? parentTool, StepRow? parent)
    {
        var args = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        foreach (var (name, value) in step.Args)
        {
            if (value is JsonObject reference
                && reference.TryGetPropertyValue("$item", out var which)
                && which is JsonValue whichValue
                && whichValue.TryGetValue<string>(out var outputName))
            {
                args[name] = parentTool is not null && parent is not null
                    ? ApiRows.Output(parentTool, parent.Data, outputName)?.DeepClone()
                    : null;
            }
            else
            {
                args[name] = value?.DeepClone();
            }
        }
        return args;
    }

    // ------------------------------------------------------------------ merge

    private ExecutedOutput Assemble(ApiPlan plan, ApiPlanOutput output, Dictionary<string, StepOutcome> results, List<string> notes)
    {
        var shown = results[output.Show];
        var shownStep = plan.Steps.First(s => s.Id == output.Show);
        var attach = output.Attach;
        var fromStep = attach is null ? null : results[attach.From];

        Dictionary<string, StepRow>? byKey = null;
        if (attach?.On is not null && fromStep is not null && shownStep.ForEach != attach.From)
        {
            byKey = new Dictionary<string, StepRow>(StringComparer.Ordinal);
            foreach (var row in fromStep.Rows)
            {
                var key = KeyOf(fromStep.Tool, row.Data, attach.On!);
                if (key is not null) byKey.TryAdd(key, row);
            }
        }

        var rows = new List<JsonObject>();
        var truncated = false;
        var unmatched = 0;
        foreach (var row in shown.Rows)
        {
            if (rows.Count >= limits.MaxTotalRows)
            {
                truncated = true;
                break;
            }

            var merged = row.Data is JsonObject obj
                ? (JsonObject)obj.DeepClone()
                : new JsonObject { ["value"] = row.Data.DeepClone() };

            if (attach is not null && fromStep is not null)
            {
                JsonObject? attached = null;
                if (shownStep.ForEach == attach.From && row.Parent is not null)
                {
                    attached = Pick(fromStep.Tool, row.Parent.Data, attach.Fields);              // provenance
                }
                else if (byKey is not null)
                {
                    var key = KeyOf(shown.Tool, row.Data, attach.On!);                         // key join
                    if (key is not null && byKey.TryGetValue(key, out var match))
                        attached = Pick(fromStep.Tool, match.Data, attach.Fields);
                    else
                        unmatched++;
                }
                merged[attach.As] = attached;
            }
            rows.Add(merged);
        }

        if (unmatched > 0 && attach is not null && fromStep is not null)
            notes.Add($"{unmatched} row(s) had no matching {EntityName(fromStep.Tool).ToLowerInvariant()}.");
        if (truncated)
            notes.Add($"Showing the first {limits.MaxTotalRows} rows.");

        return new ExecutedOutput { Title = output.Title, Entity = shown.Tool.Entity, Rows = rows, Truncated = truncated };
    }

    private static JsonObject Pick(ApiToolDefinition tool, JsonNode data, IEnumerable<string> fields)
    {
        var picked = new JsonObject();
        foreach (var field in fields)
            picked[field] = ApiRows.Output(tool, data, field)?.DeepClone();
        return picked;
    }

    private static string? KeyOf(ApiToolDefinition tool, JsonNode row, string output) =>
        ApiRows.Output(tool, row, output)?.ToJsonString();

    private static string EntityName(ApiToolDefinition tool) => tool.Entity.Length > 0 ? tool.Entity : tool.Name;

    private static string Describe(ApiToolDefinition tool, StepRow row)
    {
        foreach (var (name, def) in tool.Outputs)
        {
            if (!def.Displayable) continue;
            if (ApiRows.Output(tool, row.Data, name) is JsonValue value && value.TryGetValue<string>(out var text)) return text;
        }
        return EntityName(tool);
    }
}
