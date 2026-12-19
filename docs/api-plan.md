# API plans: answering a question with several API calls

When a question needs more than one API ("transactions for vatsal": find the client, then get each client's
transactions), Bedrock writes a **plan** and .NET runs it. Bedrock never sees API responses, so no data goes to the
model and text inside API data cannot change the plan.

```
question -> Bedrock (forced submit_plan call) -> ApiPlan -> ApiPlanValidator -> ApiPlanExecutor -> sections for the views
```

Step-by-step build order: **[api-plan-implementation-guide.md](api-plan-implementation-guide.md)**.

Code: `src/SmartSearch.Application/ApiPlanning/`. Tests: `tests/SmartSearch.Tests/ApiPlanTests.cs`.

## The plan

```json
{ "steps": [
    { "id": "c", "tool": "search_clients",   "args": { "name": "vatsal" } },
    { "id": "t", "tool": "get_transactions", "forEach": "c", "args": { "clientId": { "$item": "clientId" } } } ],
  "output": [ { "title": "Transactions", "show": "t",
                "attach": { "from": "c", "as": "client", "fields": ["fullName", "mrn"] } } ] }
```

| Part | Meaning |
|---|---|
| `forEach: "c"` | the step runs once per row of step `c` (an earlier step) |
| `{"$item": "clientId"}` | an output of the current row, by NAME (never a raw JSON path) |
| `output[].show` | the step whose rows are returned |
| `attach` | adds details from another step to each row: `row.client.fullName` |

Two ways to attach:
- **Provenance** (no key): the shown step ran `forEach` over `from`, so each row remembers its parent.
  The transaction API does not need to return any client information.
- **Key join**: `on` names an output both tools expose (for example `clientId`). Unmatched rows are kept and counted in a note.

If a step runs `forEach` and the plan has no `attach`, the validator adds one with the parent's displayable fields, so the UI always shows whose rows they are.

## Tool registry (`ApiToolDefinition`)

Each API the model may use declares: `Params` (with `ResolvableBy = "search_clients.clientId"` for values that cannot be guessed),
`Outputs` (name -> path inside ONE row, `Displayable` for fields that may be shown), `RowsPath` (where the rows are in the response),
`Entity`, `RequiredPermission` and `SideEffects`. Only tools with `SideEffects = false` can be planned.

## Validator (`ApiPlanValidator`)

Rejects: unknown tools or parameters, wrong argument types, missing required parameters (with a repair hint such as
"add a step that calls search_clients, then use forEach"), tools with side effects, tools the user has no permission for,
`forEach` that does not point at an earlier step, unknown `$item` outputs, `attach` of non-displayable fields, and too many steps.
Errors are written for the model and can be sent back for one repair round, like the query planner.

## Executor (`ApiPlanExecutor`)

- Steps at the same depth run in parallel; `forEach` fans out with `MaxConcurrency` (4) and `CallTimeout` (15 s).
- **Too-many-matches guard rail:** if a lookup step returns more than `MaxForEach` rows (default **5**), nothing is fanned out.
  `ApiPlanResult.Blocked` is set with a ready message ("I found 12 matching client records, which is more than the 5 I can look up at once.
  Please use a more precise search, for example the full name or MRN, and try again."), and no further API is called.
  Each tool can set `NarrowHint` to say what a better search looks like.
- **Suggestions:** the block also carries up to `MaxSuggestions` (5) of the matches (label = first displayable output, detail = the others, e.g.
  "John Smith" / "MRN 100245"). Each has a **pick** (`ApiPlanPick`: lookup step, key output, key value). `ApiPlanRefine.ToRefine(...)` turns the block into
  `SmartSearchResponse.Refine` (message, options with a refined question, pick token and re-run URL). When the user chooses an option,
  `ExecuteAsync(plan, picks, ct)` runs the stored plan again: the lookup runs, only the chosen row is kept, and the rest of the plan runs for it.
  No Bedrock call, and no API data is stored (the pick is only a step id, an output name and an id).
- Row caps: `MaxRowsPerCall` (25) and `MaxTotalRows` (100).
- A failed or timed-out call is reported in `Errors` with a short message; other rows are still returned (`IsPartial`).
  Exception details go to the `onError` hook, not to the user.
- No match for the lookup step: dependent steps are not called and a note says so.

## Still to wire up

1. `IApiToolInvoker` with `HttpClient`: call the API with the signed-in user's token, return the parsed JSON.
2. A planner that sends `ApiPlanPrompt.BuildSystemPrompt` / `BuildToolSchema` and returns an `ApiPlan`
   (copy `BedrockQueryPlanner`; its parser is specific to `SearchPlan`).
3. A mapper from `ApiPlanResult` to `SmartSearchResponse` sections (descriptor-driven, see the renderer README).
4. Store the plan and the resolved lookup rows in `ss.QueryLog` so layout changes and paging re-run only the last step.
5. Many matches for the lookup: use the existing "Did you mean" flow instead of fanning out silently.
6. Not built yet: an enrichment step that looks up unknown ids automatically. Today a missing lookup is rejected with a repair hint.
