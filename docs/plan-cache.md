# Plan cache (reuse plans before calling the LLM)

Many questions are the same question with a different name: "transactions for John", "transactions for Priya".
The LLM plan for them is identical except for the name. The plan cache finds an earlier similar question and
reuses its plan, so Bedrock is not called at all.

Code: `src/SmartSearch.Application/Caching/` · table: `Database/005_SmartSearch_PlanCache.sql` · tests: `tests/SmartSearch.Tests/PlanCacheTests.cs`.

> Status: written without a .NET SDK, so **not compiled or run yet** (same as the API plan code). The masking, template and
> similarity logic was checked with a script; `SqlServerPlanCacheStore` has no automated test (it needs a database).
> Run `dotnet build` and `dotnet run --project tests/SmartSearch.Tests` first.

## How it works

```
question ──► mask ──► same masked question stored?  ── yes ──► fill in the new values ──► plan (no LLM, no embedding call)
                 │                                   no
                 │                                    ▼
                 │                          embed (Titan, ~one cheap call) ──► nearest stored questions
                 │                                    ▼
                 │                     similar enough AND same number of values AND enough shared words?
                 │                                    │ yes                         │ no
                 │                                    ▼                             ▼
                 │                          fill in values ──► plan          call the LLM as today
                 ▼                                                                  │
        not cacheable (free text, too many values...) ───────────────────────────► call the LLM as today
                                                                                    │
                                          validated + ran without errors ──► StoreAsync (masked question + plan template)
```

The reused plan still goes through the normal `ApiPlanValidator` and `ApiPlanExecutor`, so every API call is made with the
user's own token and the API still decides what that user may see. The cache never skips a check.

## What is stored

Only two things, in one table shared by all tenants (`ss.PlanCache`):

| | Example |
|---|---|
| masked question | `transactions for {}` |
| plan template | `{"steps":[{"id":"c","tool":"search_clients","args":{"name":{"$param":1,"as":"string"}}}, ...]}` |

No names, ids, dates, API responses or tenant data. Tenant ids are not needed: the plan is only a recipe, the API enforces access.

## Masking (the part that protects patient data)

`QueryMasker` works from a **whitelist**. A word survives only if it is in the vocabulary (common English words plus your tool,
parameter and field names, from `PlanVocabulary.From(registry)`). Everything else (names, ids, dates, typos, free text) becomes `{}`.
So a name cannot get into the cache because a rule forgot it.

| Question | Masked | Cached? |
|---|---|---|
| `transactions for John Smith` | `transactions for {}` | yes |
| `John's transactions` | `{} transactions` | yes |
| `visits for client 100245` | `visits for client {}` | yes |
| `transactions for the lady with diabetes` | `transactions for the {} with {}` | yes (the words are gone) |
| `transactions for Ann, Bob, Cy, Dee and Eve` | | no, more than `MaxValues` (4) |
| `transactions for Ann Marie Louise Van Der Berg` | | no, a "name" longer than `MaxValueWords` (4) |
| `John Smith` | | no, no known words |

Rules to keep it safe:
- Keep the vocabulary generic. Never add names, sample patients or example data to tool descriptions (they feed the vocabulary).
- Known limit: a name that is also a vocabulary word, typed in lower case ("mark", "will"), is kept as a word. A capitalised word after the first word is always treated as a value.

## Which plans can be cached

`PlanTemplate.TryBuild` looks at every argument in the plan (`steps[*].args`):

- value that came from the question (the name, an id) becomes a placeholder `{"$param": 1, "as": "string"|"number"}`
- a known word from the question (a status like `completed`) stays as it is
- anything else, for example a date the model worked out from "last month", or a limit it chose, means **the plan is not cached**,
  because it would be wrong the next time

`$item` links between steps are kept. Plans that only ask a clarifying question (`clarify`) have no steps and should not be stored.

## Lookup guards

A stored plan is reused only if all of these hold (`PlanCacheOptions`):

1. same tool-set version (`PlanVocabulary.Fingerprint(registry)` changes when a tool, parameter or output changes)
2. cosine similarity of the embeddings is at least `MinSimilarity` (0.92)
3. the same number of values (`transactions for {}` is never used for `transactions for {} in {}`)
4. the masked questions share at least `MinWordOverlap` (0.6) of their words (`transactions for {}` and `refunds for {}` are close for an embedding, but share only 1 of 3 words, so they are refused)
5. the values fit their placeholders (a number placeholder needs a number)

## Wiring

```csharp
// DI
services.AddSingleton(new PlanCacheOptions());
services.AddSingleton(sp => new QueryMasker(PlanVocabulary.From(sp.GetRequiredService<ApiToolRegistry>()), sp.GetRequiredService<PlanCacheOptions>()));
services.AddSingleton(new TitanEmbeddingOptions());                       // amazon.titan-embed-text-v2:0, 512 dimensions
services.AddSingleton<IEmbeddingClient, BedrockTitanEmbeddingClient>();   // uses your existing IBedrockInvoker
services.AddSingleton<IPlanCacheConnectionFactory, YourPlanCacheConnectionFactory>();  // write access to the shared database
services.AddSingleton(new SqlServerPlanCacheOptions());
services.AddSingleton<IPlanCacheStore, SqlServerPlanCacheStore>();
services.AddSingleton(sp => new PlanCache(
    sp.GetRequiredService<QueryMasker>(), sp.GetRequiredService<IEmbeddingClient>(), sp.GetRequiredService<IPlanCacheStore>(),
    ApiPlanCache.ArgContainers, sp.GetRequiredService<PlanCacheOptions>(),
    ex => sp.GetRequiredService<ILogger<PlanCache>>().LogWarning(ex, "Plan cache failed; continuing without it")));
```

```csharp
// in the service that answers a question
var version = PlanVocabulary.Fingerprint(registry);
var hit = await cache.TryGetAsync(question, version, ct);
var plan = hit is null ? await planner.PlanAsync(question, ct) : ApiPlanCache.FromJson(hit.Plan)!;

var validation = validator.Validate(plan, hasPermission);
if (!validation.IsValid && hit is not null)
{
    await cache.RejectAsync(hit.EntryId, ct);                 // the stored plan no longer fits: count it, then ask the LLM
    hit = null;
    plan = await planner.PlanAsync(question, ct);
    validation = validator.Validate(plan, hasPermission);
}

var result = await executor.ExecuteAsync(validation.Plan!, ct);

if (hit is null && validation.IsValid && !result.IsBlocked && result.Errors.Count == 0 && plan.Clarify is null && plan.Steps.Count > 0)
    await cache.StoreAsync(question, ApiPlanCache.ToJson(validation.Plan!), version, ct);   // only plans that worked
```

Also call `cache.RejectAsync(hit.EntryId, ct)` when the user re-asks the same question straight away, or clicks "not what I meant".

## Storage

`SqlServerPlanCacheStore` keeps the table in `ss.PlanCache` and a copy in memory in each app instance (reloaded every 5 minutes, so
entries saved by another instance appear within that time). The search is an exact pass over all stored vectors:
at 512 floats each, 100,000 questions are about 200 MB and one search takes a few milliseconds, so no vector index is needed.
It works on any SQL Server version. On SQL Server 2025 you can use its native `vector` type behind the same `IPlanCacheStore`.

Housekeeping is in the SQL script (delete entries of old tool sets and entries nobody uses).

## Rolling out

1. Deploy with the cache in **shadow mode**: call `TryGetAsync` and `StoreAsync`, log what would have been reused, but still use the LLM plan.
2. After a week compare: how many hits (`cache.Stats.Snapshot().HitRate`), and in sampled hits was the reused plan the same as the LLM's.
3. Turn it on. Start with `MinSimilarity` 0.92; lower it only if the shadow data says wrong matches do not happen.
4. Watch `Errors` and the reject count. `Enabled = false` switches it off without a deploy of anything else.

## Cost and limits

- A hit saves the whole LLM call. A miss adds one Titan embedding call (a very small fraction of an LLM call), and a store adds one more.
- Exact repeats of the same masked question need no embedding call at all.
- Questions with computed dates ("last month") are not cached today, because the plan holds a concrete date. If you want them cached,
  let plans use relative dates (`last_30_days`) that the executor resolves at run time.
- Plans where the model chose a number that is not in the question (a limit) are not cached.
- Entries live until housekeeping removes them; a changed tool set makes old entries unreachable (new fingerprint).
