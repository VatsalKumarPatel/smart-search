# API plans: implementation guide

How to finish and ship "the AI plans several API calls, .NET runs them, the UI shows one combined result".
Read [api-plan.md](api-plan.md) first for the design. This guide is the step-by-step build order.

> **Status.** The plan model, validator, executor and prompt builder exist in
> `src/SmartSearch.Application/ApiPlanning/` with tests in `tests/SmartSearch.Tests/ApiPlanTests.cs`.
> They were written without a .NET SDK available, so the first thing to do is `dotnet build` and
> `dotnet run --project tests/SmartSearch.Tests`, and fix any compile error. Code blocks below that call
> AWS, HttpClient or the database are **illustrative sketches**, not compiled code.

## 0. The whole flow

```
user question
  -> router: predefined intent? dynamic SQL path? API plan path?          (step 8)
  -> ApiPlanService.RunAsync
       prompt + tool schema (metadata only)        ApiPlanPrompt                       (existing)
       Bedrock forced "submit_plan" call           IApiPlanner                         (step 3)
       validate, one repair round                  ApiPlanValidator                    (existing)
       clarify? did-you-mean? caps?                                                    (step 4)
       execute                                     ApiPlanExecutor + IApiToolInvoker   (existing + step 2)
  -> ApiPlanResult -> ResultItemData -> ViewModelComposer -> SmartSearchResponse       (step 5)
  -> Razor partial, or JSON for the JavaScript renderer                                (step 6)
  -> ss.QueryLog row with the plan, so layout changes / re-runs do not call Bedrock    (step 7)
```

Rule that never changes: **Bedrock sees the question and the tool catalog only. API responses never go back to it.**

## 1. Describe your APIs (the tool registry)

One `ApiToolDefinition` per read-only API the AI may use. Start with two or three. Keep them in a JSON file or an
`ss.ApiTool` table so adding an API needs no deploy.

```json
{
  "name": "search_clients",
  "description": "Find clients by (part of) a name. Returns matching clients.",
  "entity": "Client",
  "rowsPath": "data.items",
  "requiredPermission": "Clients.View",
  "params": [ { "name": "name", "type": "string", "required": true, "description": "Full or partial client name" } ],
  "narrowHint": "the full name or MRN",
  "outputs": {
    "clientId": { "path": "id",       "description": "Client id" },
    "fullName": { "path": "fullName", "description": "Display name", "displayable": true },
    "mrn":      { "path": "mrn",      "description": "Medical record number", "displayable": true }
  }
},
{
  "name": "get_transactions",
  "description": "Billing transactions of ONE client.",
  "entity": "Transaction",
  "rowsPath": "data.items",
  "requiredPermission": "Billing.View",
  "params": [ { "name": "clientId", "type": "long", "required": true, "resolvableBy": "search_clients.clientId" } ],
  "outputs": {
    "transactionId": { "path": "id" },
    "date":   { "path": "serviceDate", "displayable": true },
    "amount": { "path": "amount",      "displayable": true },
    "status": { "path": "status",      "displayable": true }
  }
}
```

How to fill each field:

| Field | Rule of thumb |
|---|---|
| `description` | Write it for the model: what the API returns and when to use it. This is what it picks tools by. |
| `rowsPath` | Dot path to the array in the response (`data.items`). Leave empty if the response itself is the array. |
| `outputs.*.path` | Dot path inside **one row**, not the whole response. |
| `displayable` | `true` only for values that may be shown next to other results. SSN, note text and similar stay `false`; the validator refuses to attach them. |
| `resolvableBy` | Set on any id parameter that users never type. It produces the repair hint "add a step that calls `search_clients`". |
| `requiredPermission` | Same permission name your menu or controller already checks. It is evaluated per user, per tool. |
| `sideEffects` | Leave `false`. Anything that creates, changes or deletes must be `true` (or simply not registered). |

Map `requiredPermission` to the existing check with the `hasPermission` function the dynamic path already receives.

## 2. Call the APIs as the signed-in user (`IApiToolInvoker`)

The executor calls this interface; you implement it with `HttpClient`. It needs to know the HTTP shape of each tool,
which the registry deliberately does not hold (it lives in the Application layer). Keep the routes next to the invoker:

```csharp
// Infrastructure (illustrative)
public sealed record ApiRoute(string Method, string PathTemplate);       // "GET", "/api/clients/{clientId}/transactions"

public sealed class HttpApiToolInvoker(
    IHttpClientFactory http,
    IReadOnlyDictionary<string, ApiRoute> routes,
    IHttpContextAccessor accessor) : IApiToolInvoker
{
    public async Task<JsonNode?> InvokeAsync(string tool, IReadOnlyDictionary<string, JsonNode?> args, CancellationToken ct)
    {
        var route = routes[tool];
        var path = route.PathTemplate;
        var query = new List<string>();
        foreach (var (name, value) in args)
        {
            var text = value?.ToString() ?? "";
            if (path.Contains("{" + name + "}")) path = path.Replace("{" + name + "}", Uri.EscapeDataString(text));
            else query.Add($"{Uri.EscapeDataString(name)}={Uri.EscapeDataString(text)}");
        }
        var url = query.Count == 0 ? path : path + "?" + string.Join("&", query);

        var client = http.CreateClient("ehr-api");
        using var request = new HttpRequestMessage(new HttpMethod(route.Method), url);
        // The USER's token, so every API enforces the user's own tenant and permissions.
        request.Headers.Authorization = AuthenticationHeaderValue.Parse(accessor.HttpContext!.Request.Headers.Authorization!);
        using var response = await client.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return JsonNode.Parse(await response.Content.ReadAsStringAsync(ct));
    }
}
```

Rules:
- **Never use an application/service credential.** Forward the user's token (or exchange it), so the API's own authorization applies.
- Only `GET` (or read-only `POST` search endpoints) can be routed. Do not register write endpoints.
- Timeouts are handled by the executor (`CallTimeout`); also set a sane `HttpClient.Timeout` as a backstop.
- Do not log URLs with ids or query strings together with user names (PHI). Log the tool name and status code.
- Register the HTTP client once (`AddHttpClient("ehr-api", c => c.BaseAddress = ...)`) with retry only for idempotent GETs, and a low retry count.

## 3. Ask Bedrock for the plan (`IApiPlanner`)

Copy `BedrockQueryPlanner` and change what it parses. The pattern is identical: forced tool call, temperature 0,
one repair round that returns the validator's errors as a `tool_result` with `is_error = true`.

```csharp
public sealed record ApiPlannerResult(ApiPlan? Plan, string? RawPlanJson, string? ToolUseId, int InputTokens, int OutputTokens, string? Error);

public interface IApiPlanner
{
    Task<ApiPlannerResult> PlanAsync(string question, string systemPrompt, JsonObject inputSchema, CancellationToken ct);
    Task<ApiPlannerResult> RepairAsync(string question, string systemPrompt, JsonObject inputSchema, ApiPlannerResult previous,
                                       IReadOnlyList<string> errors, CancellationToken ct);
}
```

Use `ApiPlanPrompt.BuildSystemPrompt(registry, today)` and `ApiPlanPrompt.BuildToolSchema(registry)` as the system prompt and the
tool's `input_schema`; the tool name is `ApiPlanPrompt.ToolName`.

Parsing: find the `tool_use` block, `JsonSerializer.Deserialize<ApiPlan>(input.ToJsonString(), options)` with
`PropertyNameCaseInsensitive = true`, exactly like `BedrockQueryPlanner.Parse`.

**If you call Bedrock with the Converse API** (the rest of the backend does), the same call looks like this
(sketch; check the current AWSSDK.BedrockRuntime types):

```csharp
var response = await bedrock.ConverseAsync(new ConverseRequest
{
    ModelId = options.ModelId,                                  // a Sonnet-class model plans better than Haiku
    System = [ new SystemContentBlock { Text = systemPrompt } ],
    Messages = [ new Message { Role = ConversationRole.User, Content = [ new ContentBlock { Text = question } ] } ],
    InferenceConfig = new InferenceConfiguration { MaxTokens = 2000, Temperature = 0 },
    ToolConfig = new ToolConfiguration
    {
        Tools = [ new Tool { ToolSpec = new ToolSpecification {
            Name = ApiPlanPrompt.ToolName,
            Description = "Return the plan of API calls that answers the question.",
            InputSchema = new ToolInputSchema { Json = /* inputSchema converted to the SDK's Document type */ } } } ],
        ToolChoice = new ToolChoice { Tool = new SpecificToolChoice { Name = ApiPlanPrompt.ToolName } }    // force the call
    },
    RequestMetadata = new() { ["tenantId"] = ctx.TenantId.ToString(), ["feature"] = "api-plan" }          // for cost attribution
}, ct);
// plan JSON = response.Output.Message.Content.First(c => c.ToolUse is not null).ToolUse.Input
```

For the repair round, send the previous `toolUse` back as an assistant message and a `toolResult` with status `Error`
containing the validator errors, then force the tool again.

Token cost: the catalog is the main input. Send only the tools relevant to the question (same idea as `SchemaRetriever`
for the SQL path) once you have more than about 15 tools.

## 4. The orchestration service (`ApiPlanService`)

Mirror `DynamicQueryService`. Sketch:

```csharp
public sealed class ApiPlanService(ApiToolRegistry registry, IApiPlanner planner, ApiPlanValidator validator,
                                   ApiPlanExecutor executor)
{
    public async Task<ApiPlanRun> RunAsync(string question, SearchContext ctx, Func<string, bool> hasPermission, DateTime today, CancellationToken ct)
    {
        var system = ApiPlanPrompt.BuildSystemPrompt(registry, today);
        var schema = ApiPlanPrompt.BuildToolSchema(registry);

        var planned = await planner.PlanAsync(question, system, schema, ct);
        var check = planned.Plan is null ? Fail(planned.Error) : validator.Validate(planned.Plan, hasPermission);

        if (!check.IsValid && planned.RawPlanJson is not null)
        {
            planned = await planner.RepairAsync(question, system, schema, planned, check.Errors, ct);   // ONE repair round
            check = planned.Plan is null ? Fail(planned.Error) : validator.Validate(planned.Plan, hasPermission);
        }
        if (!check.IsValid) return ApiPlanRun.Rejected(check.Errors);
        if (check.Plan.Steps.Count == 0) return ApiPlanRun.Clarify(check.Plan.Clarify!);                  // ask the user

        var result = await executor.ExecuteAsync(check.Plan, ct);
        return ApiPlanRun.Done(check.Plan, planned.RawPlanJson, result, planned.InputTokens, planned.OutputTokens);
    }
}
```

### Guard rail: lookup returns many rows (implemented)

"Transactions for john" can match dozens of clients. Looking up all of them is slow, expensive and shows data nobody asked for,
so the executor refuses instead of guessing:

| Lookup returns | Result |
|---|---|
| 0 rows | Nothing is fanned out; a note says "search_clients returned no results". Show "No client found". |
| 1 to `MaxForEach` rows (default 5) | The plan runs for each row. The UI shows the client name on every row (the default `attach` guarantees this). |
| More than `MaxForEach` | **Blocked.** No dependent API is called. `ApiPlanResult.Blocked` holds the count, the limit and a user-ready message. |

What the mapper (step 5) does with a block: return a response with no sections and a `SearchMessage` (kind `Info`) carrying
`result.Blocked.Message`, and do not treat it as an error. Example text:

> I found 12 matching client records, which is more than the 5 I can look up at once. Please use a more precise search, for example the full name or MRN, and try again.

Set `NarrowHint` on each lookup tool so the hint fits ("the full name or MRN", "the invoice number"). Log the block
(tool, count, limit) in `ss.QueryLog` so you can see which searches are too broad and whether the limit needs to change.

### Suggestions: let the user pick a match (implemented)

A block is more useful with a way forward, so it also carries up to `MaxSuggestions` (default 5) matches:

```csharp
var result = await executor.ExecuteAsync(plan, ct);
if (result.Blocked is { } block)
{
    var refine = ApiPlanRefine.ToRefine(block, question,
        pick => $"/smart-search/results?queryId={ctx.QueryId}&pick={Uri.EscapeDataString(pick.ToToken())}");
    return new SmartSearchResponse { QueryId = ctx.QueryId, Query = question, Layout = ResultLayout.Empty, Refine = refine };
}
```

Each option has: `label` ("John Smith"), `detail` ("MRN 100245"), `prompt` (the refined question as text:
"transactions for John Smith, MRN 100245"), `pick` (opaque token `stepId|output|value`) and `rerunUrl`.

What happens when the user picks one:
1. The UI re-runs the **stored plan** for the same `queryId` with `pick=<token>` (no Bedrock call).
2. The controller parses it with `ApiPlanPick.TryParse` and calls `executor.ExecuteAsync(plan, [pick], ct)`.
3. The executor runs the lookup again, keeps only the row whose key output equals the pick's value, and runs the rest of the plan for that one record.
   If that record is no longer returned, the result is empty with a note.

Rules:
- Suggestions show only `displayable` outputs (name, MRN...), never SSN or note text. Add a short `label` to outputs that need one (`"label": "MRN"`).
- The pick holds only a step id, an output name and an id. Validate on re-run that the step id belongs to the stored plan (the executor ignores picks for unknown steps).
- If a tool has no key output (no `{"$item": ...}` argument), options have no pick; the UI then runs `prompt` as a new search.
- The same plan and permission checks run again on the re-run, with the current user's token.

Wire-up still needed: add a `Pick` property to `SearchRequest`, read it in `SmartSearchController.Results`, and pass it to the API plan path.
The Razor path already renders `_Refine.cshtml` and `smart-search.js` handles `[data-ss-refine]`. The JavaScript renderer shows the same block and raises a `refine` event.

Optional: raise `MaxForEach` per tool or per role, not globally.

## 5. Show the result: map it into the existing view pipeline

You do not need a new UI model. Turn each `ExecutedOutput` into `ResultItemData` rows and let `ViewModelComposer`,
`ss.ViewTemplate` and `ILinkProvider` do the rest, exactly as `DynamicResponseMapper` does for SQL results.

1. **Flatten each merged row** into `ResultItemData.Fields`. Attached data becomes prefixed keys:

   ```csharp
   // row: { "date":"2026-11-02", "amount":1200, "client": { "fullName":"Vatsal Patel", "clientId":42 } }
   // -> Fields: date, amount, client_fullName, client_clientId
   static IReadOnlyDictionary<string, object?> Flatten(JsonObject row) { /* recurse, join keys with "_" */ }
   ```

   `EntityType` = `ExecutedOutput.Entity` (`"Transaction"`), `EntityId` = the row's id output, `ClientId` = the attached client's id
   (this is what makes the access/caseload checks and "open client" links work).

2. **Add a view template** (a row in `ss.ViewTemplate`) for the entity. `FieldMap` already supports everything needed:

   ```json
   { "title": "{client_fullName}", "subtitle": "MRN {client_mrn}",
     "fields": [ { "key": "date", "label": "Date", "type": "date" },
                 { "key": "amount", "label": "Amount", "type": "number" },
                 { "key": "status", "label": "Status", "type": "badge" } ],
     "badges": [ { "key": "status", "toneMap": { "Paid": "Success", "Denied": "Danger" } } ],
     "primaryLink": "ClientChart", "secondaryLinks": ["TransactionDetail"] }
   ```

3. **Add an `ILinkProvider`** for each new `EntityType` (`Transaction`) so rows link to existing pages. URLs always come from
   `ILinkProvider` (permission-checked), never from API data or from the model.

4. **One section per `ExecutedOutput`**, titled with `output.title`. Put `result.Notes` into `SmartSearchResponse.Notes` and `result.Errors`
   into a warning `Message` on the affected section ("Transactions for B Two could not be loaded"). Set `HasMore` when `Truncated`.

5. **Add `ss.LayoutRule` rows** for the new entity (List by default for many rows, Cards for a few). The layout toggle and
   the JavaScript renderer work from `AvailableLayouts`, so there is no UI change.

Start with `DynamicResponseMapper.cs`: copy it to `ApiPlanResponseMapper.cs`, replace `DynamicSection` by `ExecutedOutput`.

## 6. Pagination and "view all"

Do not build paging for combined results in the first release. Cap rows (already: 25 per call, 100 total) and add a
"View all" link per client to the existing screen (`ILinkProvider` secondary link with the client id). Add paging per API later,
only for APIs where it matters, using a `paging` block in the tool definition (see the renderer README for the idea).

## 7. Store the plan and support re-runs

`ss.QueryLog` already stores the plan for dynamic queries. Do the same for API plans:

- `IntentCode = 'ApiPlan'`, `IntentJson = plan JSON`, plus input/output tokens, planner time, total API time, step count, error count.
- **Never store API response data.** Store the plan and the resolved ids of the lookup step only (they are ids, not content).
- A layout change or re-run executes the stored plan again with the current user's token and permissions, **without calling Bedrock**.
- A "too many matches" choice is pinned with `ExecuteAsync(plan, picks, ct)` (see step 4): the lookup runs again and only the chosen row is kept.
  Store the plan JSON; the pick arrives with the next request.
- Re-validate the stored plan before every re-run (permissions and the tool catalog may have changed), and only let the user who created
  a query id re-run it.

## 8. Choose between the three paths

| Question looks like | Path |
|---|---|
| Matches a predefined intent ("latest visit for vatsal") | Predefined intent (fastest, hand tuned) |
| Needs data only the read-only database views have | Dynamic SQL plan (`DynamicQueryService`) |
| Needs data that only exists behind an API, or several APIs | API plan (`ApiPlanService`) |

Keep the router simple: predefined first; then pick by which catalog (semantic catalog or tool registry) covers the entities in the question.
Do not let one planner use both SQL and APIs until each path is solid. If a question needs both, use two sections, one per path.

## 9. Register it (dependency injection)

```csharp
services.AddSingleton(new ApiPlanLimits());                                   // MaxForEach = too-many-matches limit (5), MaxRowsPerCall, CallTimeout
services.AddSingleton(sp => new ApiToolRegistry(sp.GetRequiredService<IApiToolCatalogSource>().Load()));
services.AddSingleton<ApiPlanValidator>();
services.AddScoped<IApiToolInvoker, HttpApiToolInvoker>();                    // scoped: it reads the current user's token
services.AddScoped<ApiPlanExecutor>(sp => new ApiPlanExecutor(
    sp.GetRequiredService<ApiToolRegistry>(), sp.GetRequiredService<IApiToolInvoker>(), sp.GetRequiredService<ApiPlanLimits>(),
    (tool, ex) => sp.GetRequiredService<ILogger<ApiPlanExecutor>>().LogWarning(ex, "API step {Tool} failed", tool.Name)));
services.AddSingleton<IApiPlanner, BedrockApiPlanner>();
services.AddScoped<ApiPlanService>();
```

Log the tool name and exception type, not the arguments (they contain client ids and names).

## 10. Security checklist (review before enabling for users)

- [ ] Every API call uses the signed-in user's token; tenant isolation is enforced by the API, not by this code.
- [ ] Only read-only tools registered; every tool has `requiredPermission` matching the existing menu/controller permission.
- [ ] `displayable` is `false` for anything sensitive (SSN, note text, free-text clinical content).
- [ ] The executor caps are set (steps, `MaxForEach` guard rail, concurrency, rows, timeout) and load-tested.
- [ ] `NarrowHint` is set on every lookup tool, and the UI shows `Blocked.Message` as an information message.
- [ ] Bedrock gets metadata only; no API data in prompts, logs sent to the model, or the repair message.
- [ ] Links are built by `ILinkProvider` only. The renderer also refuses unsafe URLs.
- [ ] Error messages shown to users are the short ones from the executor. Exception details go to server logs only.
- [ ] Rate limit smart search per user (each question can cause up to `MaxSteps` x `MaxForEach` calls).
- [ ] Cost: send `requestMetadata` (`tenantId`, `feature=api-plan`) on the Converse call; see `docs/bedrock-tenant-cost-attribution.md`.
- [ ] A query id can only be re-run by the user who created it.

## 11. Testing

1. `dotnet run --project tests/SmartSearch.Tests` runs the existing checks plus the API plan checks (validator, executor, limits, partial failure, prompt).
2. Add a **golden plan suite**: a list of real questions with the plan you expect (like `ss.SemExample`). In CI, run each expected plan
   through the validator against the real registry file, so a registry change cannot silently break a known question.
3. Add an `HttpApiToolInvoker` test with a fake `HttpMessageHandler`: path/query building, token forwarding, non-2xx handling.
4. Do a manual run against a test tenant for the questions below, with Bedrock logging on, and review plans before widening access.

Starter questions: "transactions for vatsal", "last transactions for vatsl" (typo), "transactions for john" (many matches),
"billing for a client I cannot access", "transactions for nobody-that-exists", and one question that no tool can answer (expects a clarify or reject).

## 12. Add a new API later (checklist)

1. Add its `ApiToolDefinition` (description, params, outputs, `displayable`, permission).
2. Add its route to the invoker's route map.
3. Add a view template, a layout rule and (if rows link somewhere) an `ILinkProvider`.
4. Add 2 or 3 golden questions with the expected plan.
5. Run the tests, then try the questions in a test tenant.

## 13. Suggested delivery order

| Phase | Deliverable | Done when |
|---|---|---|
| 1 | Build and test the existing code; registry with `search_clients` + `get_transactions`; `HttpApiToolInvoker` | The plan tests pass and a hand-written plan returns real rows |
| 2 | `BedrockApiPlanner` + `ApiPlanService` with one repair round | "transactions for vatsal" produces the right plan and rows |
| 3 | Mapper, view template, link provider, layout rule | The result appears in the existing UI with client names and links |
| 4 | Query log, re-run, did-you-mean pin (`seeds`) | Layout change and picking a client do not call Bedrock |
| 5 | More APIs, golden suite, rate limits, cost tags | Security checklist is fully ticked |
| 6 | Chart/timeline views and JSON endpoint for the JavaScript renderer | See `src/SmartSearch.Web/wwwroot/smart-search/renderer/README.md` |

## Known gaps in the current code

- No automatic lookup-step insertion: a missing lookup is rejected with a repair hint (the model fixes it in the repair round).
- `SearchRequest` and the controller do not accept `pick` yet (step 4, wire-up).
- Sorting of merged rows across clients is not done; rows are in lookup order. Add a `sortBy` to the plan output if needed.
- Attach property names (`as`) can overwrite a field of the same name on the API row. Choose `as` names that APIs do not use (`client`).
- Dot paths only (`data.items`, `client.name`). Array indexing is not supported.
