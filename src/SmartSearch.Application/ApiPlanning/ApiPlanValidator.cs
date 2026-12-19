using System.Text.Json.Nodes;

namespace SmartSearch.Application.ApiPlanning;

public sealed record ApiPlanValidation(bool IsValid, IReadOnlyList<string> Errors, ApiPlan Plan);

/// <summary>
/// The safety gate for an AI-written API plan. Nothing is called until this passes.
/// It also fixes what can be fixed safely: a missing output list, and a missing "attach" when a step runs forEach
/// (so the UI always shows who the rows belong to, whatever the model wrote).
/// Errors are written for the model: they are sent back for one repair round.
/// </summary>
public sealed class ApiPlanValidator(ApiToolRegistry registry, ApiPlanLimits limits)
{
    public ApiPlanValidation Validate(ApiPlan plan, Func<string, bool> hasPermission)
    {
        var errors = new List<string>();

        if (plan.Steps.Count == 0)
        {
            if (string.IsNullOrWhiteSpace(plan.Clarify)) errors.Add("The plan has no steps and no clarifying question.");
            return new ApiPlanValidation(errors.Count == 0, errors, plan);
        }
        if (plan.Steps.Count > limits.MaxSteps) errors.Add($"Too many steps ({plan.Steps.Count}); the maximum is {limits.MaxSteps}.");

        var stepsById = new Dictionary<string, ApiPlanStep>(StringComparer.Ordinal);
        var toolsByStep = new Dictionary<string, ApiToolDefinition>(StringComparer.Ordinal);

        foreach (var step in plan.Steps)
        {
            if (string.IsNullOrWhiteSpace(step.Id))
            {
                errors.Add("Every step needs an id.");
                continue;
            }
            if (stepsById.ContainsKey(step.Id))
            {
                errors.Add($"Step id '{step.Id}' is used twice.");
                continue;
            }

            ApiToolDefinition? tool = null;
            if (!registry.TryGet(step.Tool, out tool))
            {
                errors.Add($"Step '{step.Id}': unknown tool '{step.Tool}'.");
            }
            else
            {
                if (tool.SideEffects) errors.Add($"Step '{step.Id}': tool '{tool.Name}' changes data and cannot be used.");
                if (tool.RequiredPermission is not null && !hasPermission(tool.RequiredPermission))
                    errors.Add($"Step '{step.Id}': the user does not have access to '{tool.Name}'.");
                toolsByStep[step.Id] = tool;
            }

            ApiToolDefinition? parentTool = null;
            if (step.ForEach is not null)
            {
                if (!stepsById.ContainsKey(step.ForEach))
                    errors.Add($"Step '{step.Id}': forEach must name an EARLIER step, but '{step.ForEach}' is not one.");
                else
                    toolsByStep.TryGetValue(step.ForEach, out parentTool);
            }

            if (tool is not null) CheckArgs(step, tool, parentTool, errors);

            stepsById[step.Id] = step;
        }

        CheckOutputs(plan, stepsById, toolsByStep, errors);
        return new ApiPlanValidation(errors.Count == 0, errors, plan);
    }

    private static void CheckArgs(ApiPlanStep step, ApiToolDefinition tool, ApiToolDefinition? parentTool, List<string> errors)
    {
        foreach (var (name, value) in step.Args)
        {
            var param = tool.Params.FirstOrDefault(p => p.Name == name);
            if (param is null)
            {
                errors.Add($"Step '{step.Id}': tool '{tool.Name}' has no parameter '{name}'.");
                continue;
            }

            if (value is JsonObject reference)
            {
                if (!reference.TryGetPropertyValue("$item", out var which) || which is not JsonValue whichValue || !whichValue.TryGetValue<string>(out var outputName))
                {
                    errors.Add($"Step '{step.Id}': argument '{name}' must be a plain value or {{\"$item\": \"outputName\"}}.");
                }
                else if (step.ForEach is null)
                {
                    errors.Add($"Step '{step.Id}': {{\"$item\"}} can only be used in a step that has forEach.");
                }
                else if (parentTool is not null && !parentTool.Outputs.ContainsKey(outputName))
                {
                    errors.Add($"Step '{step.Id}': '{parentTool.Name}' has no output '{outputName}'. Available: {string.Join(", ", parentTool.Outputs.Keys)}.");
                }
                continue;
            }

            if (!MatchesType(value, param.Type))
                errors.Add($"Step '{step.Id}': argument '{name}' must be of type {param.Type}.");
        }

        foreach (var param in tool.Params.Where(p => p.Required))
        {
            if (step.Args.ContainsKey(param.Name)) continue;
            if (param.ResolvableBy is not null)
            {
                var source = param.ResolvableBy.Split('.');
                var lookupTool = source[0];
                var lookupOutput = source.Length > 1 ? source[1] : param.Name;
                errors.Add($"Step '{step.Id}': '{param.Name}' of '{tool.Name}' cannot be guessed. Add an earlier step that calls '{lookupTool}', " +
                           $"then give this step forEach set to that step's id and the argument {{\"$item\": \"{lookupOutput}\"}}.");
            }
            else
            {
                errors.Add($"Step '{step.Id}': required parameter '{param.Name}' of '{tool.Name}' is missing.");
            }
        }
    }

    private static bool MatchesType(JsonNode? value, string type)
    {
        if (value is not JsonValue v) return false;
        return type switch
        {
            "long" or "number" => v.TryGetValue<double>(out _),
            "bool" => v.TryGetValue<bool>(out _),
            _ => v.TryGetValue<string>(out _),   // string, date
        };
    }

    private void CheckOutputs(ApiPlan plan, Dictionary<string, ApiPlanStep> stepsById, Dictionary<string, ApiToolDefinition> toolsByStep, List<string> errors)
    {
        if (plan.Output.Count == 0)
            plan.Output.Add(new ApiPlanOutput { Show = plan.Steps[^1].Id });

        foreach (var output in plan.Output)
        {
            if (!stepsById.TryGetValue(output.Show, out var shown))
            {
                errors.Add($"Output shows step '{output.Show}', which does not exist.");
                continue;
            }
            toolsByStep.TryGetValue(shown.Id, out var shownTool);

            // Always show who a fan-out row belongs to, even when the model forgot to ask.
            if (output.Attach is null && shown.ForEach is not null && toolsByStep.TryGetValue(shown.ForEach, out var parentTool))
            {
                output.Attach = new ApiAttach { From = shown.ForEach, As = DefaultName(parentTool) };
            }

            if (output.Attach is null) continue;
            var attach = output.Attach;

            if (!stepsById.ContainsKey(attach.From) || !toolsByStep.TryGetValue(attach.From, out var fromTool))
            {
                errors.Add($"attach.from '{attach.From}' is not a valid step.");
                continue;
            }
            if (string.IsNullOrWhiteSpace(attach.As)) attach.As = DefaultName(fromTool);

            if (attach.Fields.Count == 0)
                attach.Fields = fromTool.Outputs.Where(o => o.Value.Displayable).Select(o => o.Key).ToList();

            foreach (var field in attach.Fields)
            {
                if (!fromTool.Outputs.TryGetValue(field, out var def) || !def.Displayable)
                    errors.Add($"attach field '{field}' is not a displayable output of '{fromTool.Name}'.");
            }

            var provenance = shown.ForEach == attach.From;
            if (!provenance)
            {
                if (attach.On is null)
                {
                    errors.Add($"attach from '{attach.From}' needs 'on' (an output both steps share), because step '{shown.Id}' does not run forEach over '{attach.From}'.");
                }
                else if (!fromTool.Outputs.ContainsKey(attach.On) || shownTool is null || !shownTool.Outputs.ContainsKey(attach.On))
                {
                    errors.Add($"attach.on '{attach.On}' must be an output of both '{fromTool.Name}' and '{shownTool?.Name ?? shown.Tool}'.");
                }
            }
        }
    }

    private static string DefaultName(ApiToolDefinition tool) =>
        tool.Entity.Length == 0 ? "parent" : char.ToLowerInvariant(tool.Entity[0]) + tool.Entity[1..];
}
