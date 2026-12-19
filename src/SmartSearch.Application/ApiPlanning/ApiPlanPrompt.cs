using System.Text;
using System.Text.Json.Nodes;

namespace SmartSearch.Application.ApiPlanning;

/// <summary>
/// Builds what Bedrock sees: the tool catalog (names, meaning, parameters, outputs) and the JSON schema of the
/// input schema of the forced "submit_plan" tool call. Only metadata is sent, never data.
/// </summary>
public static class ApiPlanPrompt
{
    public const string ToolName = "submit_plan";

    public static string BuildSystemPrompt(ApiToolRegistry registry, DateTime today)
    {
        var sb = new StringBuilder();
        sb.AppendLine("You plan which read-only APIs to call to answer a question from a user of an EHR. You never see data.");
        sb.AppendLine($"Today is {today:yyyy-MM-dd}. Always answer by calling the {ToolName} tool.");
        sb.AppendLine();
        sb.AppendLine("PLAN RULES");
        sb.AppendLine("- A plan is a list of steps. Each step calls ONE tool and has a short id (\"c\", \"t\").");
        sb.AppendLine("- If a tool needs a value you do not know (an id), first add a step that looks it up, then give the later step");
        sb.AppendLine("  \"forEach\": <id of the lookup step> and pass the value as {\"$item\": \"<output name>\"}.");
        sb.AppendLine("- A forEach step runs once per row of the earlier step. Never invent ids.");
        sb.AppendLine("- \"output\" says which step's rows to show. Use \"attach\" to add details from another step to every row,");
        sb.AppendLine("  for example attach the client's name to each transaction: {\"from\":\"c\",\"as\":\"client\",\"fields\":[\"fullName\"]}.");
        sb.AppendLine("  attach.fields must be outputs of the from-step's tool. If the shown step does not run forEach over the from-step,");
        sb.AppendLine("  also set attach.on to an output that both tools expose.");
        sb.AppendLine("- Pass names and other search text exactly as the user wrote them. Never guess a surname, id or spelling.");
        sb.AppendLine("  If a search matches too many records the system asks the user to be more precise, so do not try to work around it.");
        sb.AppendLine("- If the question is too vague to plan, set \"clarify\" to one short question and no steps.");
        sb.AppendLine();
        sb.AppendLine("TOOLS");
        foreach (var tool in registry.All.Where(t => !t.SideEffects))
        {
            sb.AppendLine($"- {tool.Name}: {tool.Description}");
            foreach (var p in tool.Params)
            {
                var hint = p.ResolvableBy is null ? "" : $" (get it from {p.ResolvableBy})";
                sb.AppendLine($"    param {p.Name}: {p.Type}{(p.Required ? ", required" : "")}{hint}. {p.Description}");
            }
            foreach (var (name, output) in tool.Outputs)
                sb.AppendLine($"    output {name}{(output.Displayable ? "" : " (internal)")}: {output.Description}");
        }
        return sb.ToString();
    }

    public static JsonObject BuildToolSchema(ApiToolRegistry registry)
    {
        var toolNames = new JsonArray();
        foreach (var tool in registry.All.Where(t => !t.SideEffects)) toolNames.Add(tool.Name);

        var spec = new JsonObject
        {
            ["name"] = ToolName,
            ["description"] = "Submit the plan of API calls that answers the question.",
            ["input_schema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["steps"] = new JsonObject
                    {
                        ["type"] = "array",
                        ["items"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["id"] = new JsonObject { ["type"] = "string" },
                                ["tool"] = new JsonObject { ["type"] = "string", ["enum"] = toolNames },
                                ["forEach"] = new JsonObject { ["type"] = "string" },
                                ["args"] = new JsonObject { ["type"] = "object" },
                            },
                            ["required"] = new JsonArray("id", "tool"),
                        },
                    },
                    ["output"] = new JsonObject
                    {
                        ["type"] = "array",
                        ["items"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["title"] = new JsonObject { ["type"] = "string" },
                                ["show"] = new JsonObject { ["type"] = "string" },
                                ["attach"] = new JsonObject
                                {
                                    ["type"] = "object",
                                    ["properties"] = new JsonObject
                                    {
                                        ["from"] = new JsonObject { ["type"] = "string" },
                                        ["as"] = new JsonObject { ["type"] = "string" },
                                        ["on"] = new JsonObject { ["type"] = "string" },
                                        ["fields"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } },
                                    },
                                    ["required"] = new JsonArray("from"),
                                },
                            },
                            ["required"] = new JsonArray("show"),
                        },
                    },
                    ["clarify"] = new JsonObject { ["type"] = "string" },
                },
            },
        };

        // Same contract as PlanPrompt.ToolSchema: the planner wraps this as the tool's input_schema and forces the call.
        return (JsonObject)spec["input_schema"]!.DeepClone();
    }
}
