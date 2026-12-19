using System.Text.Json;
using System.Text.Json.Nodes;
using SmartSearch.Application.ApiPlanning;

// Tests for the multi-API plan: validator, executor (provenance and key join), limits, partial failure.
// No AWS and no real APIs: tools are fakes that return canned JSON.

internal static class ApiPlanTests
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private static ApiToolRegistry Registry() => new(
    [
        new ApiToolDefinition
        {
            Name = "search_clients", Description = "Find clients by name.", Entity = "Client", RowsPath = "data.items", NarrowHint = "the full name or MRN",
            Params = [new ApiToolParam { Name = "name", Type = "string", Required = true }],
            Outputs = new()
            {
                ["clientId"] = new ApiToolOutput { Path = "id" },
                ["fullName"] = new ApiToolOutput { Path = "name", Displayable = true },
                ["mrn"] = new ApiToolOutput { Path = "mrn", Displayable = true, Label = "MRN" },
                ["ssn"] = new ApiToolOutput { Path = "ssn" },       // not displayable: can never be attached
            },
        },
        new ApiToolDefinition
        {
            Name = "get_transactions", Description = "Transactions of one client.", Entity = "Transaction", RowsPath = "data.items",
            Params = [new ApiToolParam { Name = "clientId", Type = "long", Required = true, ResolvableBy = "search_clients.clientId" }],
            Outputs = new() { ["clientId"] = new ApiToolOutput { Path = "clientId" }, ["amount"] = new ApiToolOutput { Path = "amount", Displayable = true } },
        },
        new ApiToolDefinition
        {
            Name = "all_transactions", Description = "All transactions in a period (rows carry only a clientId).", Entity = "Transaction", RowsPath = "data.items",
            Params = [new ApiToolParam { Name = "month", Type = "string", Required = true }],
            Outputs = new() { ["clientId"] = new ApiToolOutput { Path = "clientId" }, ["amount"] = new ApiToolOutput { Path = "amount", Displayable = true } },
        },
        new ApiToolDefinition { Name = "delete_client", Description = "Deletes.", Entity = "Client", SideEffects = true },
        new ApiToolDefinition { Name = "get_billing", Description = "Billing.", Entity = "Charge", RequiredPermission = "Billing.View", RowsPath = "items" },
    ]);

    private sealed class FakeInvoker(Func<string, IReadOnlyDictionary<string, JsonNode?>, JsonNode?> respond) : IApiToolInvoker
    {
        public List<string> Calls { get; } = [];
        public int MaxParallel { get; private set; }
        private int _running;

        public async Task<JsonNode?> InvokeAsync(string tool, IReadOnlyDictionary<string, JsonNode?> args, CancellationToken ct)
        {
            lock (Calls) Calls.Add(tool + "(" + string.Join(",", args.Select(a => a.Key + "=" + a.Value?.ToJsonString())) + ")");
            var now = Interlocked.Increment(ref _running);
            lock (Calls) MaxParallel = Math.Max(MaxParallel, now);
            try
            {
                await Task.Delay(20, ct);
                return respond(tool, args);
            }
            finally
            {
                Interlocked.Decrement(ref _running);
            }
        }
    }

    private static JsonNode Items(params string[] rows) => JsonNode.Parse("{\"data\":{\"items\":[" + string.Join(",", rows) + "]}}")!;

    private static ApiPlan Plan(string json) => JsonSerializer.Deserialize<ApiPlan>(json, Json)!;

    private const string TransactionsForName = """
        {"steps":[
          {"id":"c","tool":"search_clients","args":{"name":"vatsal"}},
          {"id":"t","tool":"get_transactions","forEach":"c","args":{"clientId":{"$item":"clientId"}}}],
         "output":[{"title":"Transactions","show":"t","attach":{"from":"c","as":"client","fields":["fullName","mrn"]}}]}
        """;

    public static async Task<int> RunAsync()
    {
        var failures = 0;
        void Check(bool ok, string what)
        {
            Console.WriteLine($"  {(ok ? "PASS" : "FAIL")}  {what}");
            if (!ok) failures++;
        }

        var limits = new ApiPlanLimits();
        var validator = new ApiPlanValidator(Registry(), limits);
        Func<string, bool> allow = _ => true;

        Console.WriteLine("\n== API plan: validator");
        {
            var v = validator.Validate(Plan(TransactionsForName), allow);
            Check(v.IsValid, "client lookup + per-client transactions is valid");
        }
        {
            var v = validator.Validate(Plan("""{"steps":[{"id":"t","tool":"get_transactions","args":{"clientId":42}}]}"""), allow);
            Check(v.IsValid, "a literal id is fine when the model already knows it");
        }
        {
            var v = validator.Validate(Plan("""{"steps":[{"id":"t","tool":"get_transactions","args":{}}]}"""), allow);
            Check(!v.IsValid && v.Errors.Any(e => e.Contains("search_clients") && e.Contains("forEach")), "missing clientId → repair hint names the lookup tool and forEach");
        }
        {
            var v = validator.Validate(Plan("""{"steps":[{"id":"x","tool":"delete_client","args":{}}]}"""), allow);
            Check(!v.IsValid && v.Errors.Any(e => e.Contains("changes data")), "tools with side effects are rejected");
        }
        {
            var v = validator.Validate(Plan("""{"steps":[{"id":"b","tool":"get_billing","args":{}}]}"""), s => s != "Billing.View");
            Check(!v.IsValid && v.Errors.Any(e => e.Contains("does not have access")), "tool permission is checked per user");
        }
        {
            var v = validator.Validate(Plan("""{"steps":[{"id":"x","tool":"nope","args":{}}]}"""), allow);
            Check(!v.IsValid && v.Errors.Any(e => e.Contains("unknown tool")), "unknown tool rejected");
        }
        {
            var v = validator.Validate(Plan("""
              {"steps":[{"id":"t","tool":"get_transactions","forEach":"c","args":{"clientId":{"$item":"clientId"}}},
                        {"id":"c","tool":"search_clients","args":{"name":"a"}}]}
              """), allow);
            Check(!v.IsValid && v.Errors.Any(e => e.Contains("EARLIER")), "forEach must point at an earlier step (no cycles)");
        }
        {
            var v = validator.Validate(Plan("""
              {"steps":[{"id":"c","tool":"search_clients","args":{"name":"a"}},
                        {"id":"t","tool":"get_transactions","forEach":"c","args":{"clientId":{"$item":"nothing"}}}]}
              """), allow);
            Check(!v.IsValid && v.Errors.Any(e => e.Contains("no output 'nothing'")), "$item must name a real output");
        }
        {
            var v = validator.Validate(Plan("""{"steps":[{"id":"c","tool":"search_clients","args":{"name":"a"}}],"output":[{"show":"c","attach":{"from":"c","as":"x","fields":["ssn"]}}]}"""), allow);
            Check(!v.IsValid && v.Errors.Any(e => e.Contains("displayable")), "non-displayable fields (ssn) can never be attached");
        }
        {
            var v = validator.Validate(Plan("""
              {"steps":[{"id":"c","tool":"search_clients","args":{"name":"a"}},{"id":"t","tool":"all_transactions","args":{"month":"2026-11"}}],
               "output":[{"show":"t","attach":{"from":"c","as":"client","fields":["fullName"]}}]}
              """), allow);
            Check(!v.IsValid && v.Errors.Any(e => e.Contains("needs 'on'")), "attach without forEach needs a join key");
        }
        {
            var plan = Plan("""
              {"steps":[{"id":"c","tool":"search_clients","args":{"name":"a"}},
                        {"id":"t","tool":"get_transactions","forEach":"c","args":{"clientId":{"$item":"clientId"}}}]}
              """);
            var v = validator.Validate(plan, allow);
            var attach = plan.Output.Count == 1 ? plan.Output[0].Attach : null;
            Check(v.IsValid && attach is { From: "c", As: "client" } && attach.Fields.SequenceEqual(new[] { "fullName", "mrn" }),
                "forEach with no output/attach → default attach of the parent's displayable fields (client info always shown)");
        }
        {
            var v = validator.Validate(new ApiPlan(), allow);
            Check(!v.IsValid, "empty plan without clarify is invalid");
            v = validator.Validate(new ApiPlan { Clarify = "Which month?" }, allow);
            Check(v.IsValid, "clarify-only plan is valid");
        }

        Console.WriteLine("\n== API plan: executor, provenance merge (one call per client)");
        {
            var invoker = new FakeInvoker((tool, args) => tool switch
            {
                "search_clients" => Items("""{"id":1,"name":"Vatsal Patel","mrn":"100245","ssn":"123"}""", """{"id":2,"name":"Vatsal Shah","mrn":"100300","ssn":"456"}"""),
                "get_transactions" => args["clientId"]!.GetValue<long>() == 1
                    ? Items("""{"amount":1200}""", """{"amount":300}""")      // note: transactions carry NO client info
                    : Items("""{"amount":950}"""),
                _ => Items(),
            });
            var plan = Plan(TransactionsForName);
            validator.Validate(plan, allow);
            var result = await new ApiPlanExecutor(Registry(), invoker, limits).ExecuteAsync(plan, default);
            var rows = result.Outputs[0].Rows;
            Check(rows.Count == 3 && !result.IsPartial, "3 transactions from 2 clients, no errors");
            Check(rows[0]["client"]!["fullName"]!.GetValue<string>() == "Vatsal Patel" && rows[2]["client"]!["fullName"]!.GetValue<string>() == "Vatsal Shah",
                "every row carries its client (by provenance, not by a key in the response)");
            Check(rows[0]["client"]!["mrn"]!.GetValue<string>() == "100245" && rows[0]["amount"]!.GetValue<int>() == 1200, "client and transaction fields side by side");
            Check(rows[0]["client"]!["ssn"] is null && rows[0]["client"]!["clientId"] is null, "only the requested fields are attached");
            Check(invoker.Calls.Count == 3 && invoker.Calls[0].StartsWith("search_clients"), "1 search + 1 call per client");
            Check(result.Outputs[0].Title == "Transactions" && result.Outputs[0].Entity == "Transaction", "title and entity carried for the view layer");
        }

        Console.WriteLine("\n== API plan: executor, key join");
        {
            var invoker = new FakeInvoker((tool, _) => tool switch
            {
                "search_clients" => Items("""{"id":1,"name":"Vatsal Patel","mrn":"100245"}"""),
                "all_transactions" => Items("""{"clientId":1,"amount":10}""", """{"clientId":9,"amount":20}"""),
                _ => Items(),
            });
            var plan = Plan("""
              {"steps":[{"id":"c","tool":"search_clients","args":{"name":"vatsal"}},{"id":"t","tool":"all_transactions","args":{"month":"2026-11"}}],
               "output":[{"title":"Transactions","show":"t","attach":{"from":"c","as":"client","on":"clientId","fields":["fullName"]}}]}
              """);
            Check(validator.Validate(plan, allow).IsValid, "key-join plan is valid");
            var result = await new ApiPlanExecutor(Registry(), invoker, limits).ExecuteAsync(plan, default);
            var rows = result.Outputs[0].Rows;
            Check(rows.Count == 2 && rows[0]["client"]!["fullName"]!.GetValue<string>() == "Vatsal Patel", "row joined to its client on clientId");
            Check(rows[1]["client"] is null && result.Notes.Any(n => n.Contains("1 row(s) had no matching client")), "unmatched row is kept, with a note");
            Check(invoker.MaxParallel == 2, "independent steps run in parallel");
        }

        Console.WriteLine("\n== API plan: limits and failures");
        {
            // guard rail: "transactions for john" matches 12 clients -> nothing is fanned out, the user is asked to be more precise
            var many = Enumerable.Range(1, 12).Select(i => $$"""{"id":{{i}},"name":"John {{i}}","mrn":"M{{i}}"}""").ToArray();
            var invoker = new FakeInvoker((tool, _) => tool == "search_clients" ? Items(many) : Items("""{"amount":1}"""));
            var plan = Plan(TransactionsForName);
            validator.Validate(plan, allow);
            var result = await new ApiPlanExecutor(Registry(), invoker, limits).ExecuteAsync(plan, default);
            Check(result.IsBlocked && result.Outputs.Count == 0, "more than 5 matching clients → plan is blocked, no results");
            Check(invoker.Calls.Count == 1 && invoker.Calls[0].StartsWith("search_clients"), "only the lookup ran; get_transactions was never called");
            Check(result.Blocked!.Count == 12 && result.Blocked.Max == 5 && result.Blocked.Entity == "Client", "block reports how many matched and the limit");
            Check(result.Blocked.Message.Contains("12 matching client records") && result.Blocked.Message.Contains("more than the 5")
                  && result.Blocked.Message.Contains("more precise") && result.Blocked.Message.Contains("the full name or MRN"),
                "message asks for a more precise search and uses the tool's hint");
        }
        {
            // suggestions + pinning: the user picks one of the offered matches and the same plan runs for just that client
            var many = Enumerable.Range(1, 12).Select(i => $$"""{"id":{{i}},"name":"John {{i}}","mrn":"M{{i}}"}""").ToArray();
            var invoker = new FakeInvoker((tool, args) => tool == "search_clients" ? Items(many) : Items("""{"amount":7}"""));
            var plan = Plan(TransactionsForName);
            validator.Validate(plan, allow);
            var executor = new ApiPlanExecutor(Registry(), invoker, limits);
            var blocked = (await executor.ExecuteAsync(plan, default)).Blocked!;

            Check(blocked.Suggestions.Count == 5, "a blocked search offers up to 5 matches to choose from");
            Check(blocked.Suggestions[0].Label == "John 1" && blocked.Suggestions[0].Detail == "MRN M1", "suggestion shows name and a labelled detail (never non-displayable fields)");
            Check(blocked.Suggestions[2].Pick == new ApiPlanPick("c", "clientId", "3"), "each suggestion carries a pick: step, key output and the key value");
            Check(blocked.SearchText == "vatsal", "the original search text is kept to build the refined question");

            Check(ApiPlanPick.TryParse(blocked.Suggestions[2].Pick!.ToToken(), out var parsed) && parsed == blocked.Suggestions[2].Pick, "pick token round-trips");
            Check(!ApiPlanPick.TryParse("garbage", out _) && !ApiPlanPick.TryParse(null, out _), "bad pick tokens are rejected");

            invoker.Calls.Clear();
            var chosen = await executor.ExecuteAsync(plan, [blocked.Suggestions[2].Pick!], default);
            Check(!chosen.IsBlocked && chosen.Outputs[0].Rows.Count == 1, "picking one match runs the plan for that client only");
            Check(chosen.Outputs[0].Rows[0]["client"]!["fullName"]!.GetValue<string>() == "John 3", "and the right client is attached");
            Check(invoker.Calls.Count == 2 && invoker.Calls[1].Contains("clientId=3"), "1 search + 1 transactions call for client 3, no Bedrock involved");

            var gone = await executor.ExecuteAsync(plan, [new ApiPlanPick("c", "clientId", "999")], default);
            Check(gone.Outputs[0].Rows.Count == 0 && gone.Notes.Any(n => n.Contains("no longer in the results")), "a pick that no longer matches gives an empty result with a note");

            var refine = ApiPlanRefine.ToRefine(blocked, "transactions for vatsal", p => "/smart-search/results?pick=" + Uri.EscapeDataString(p.ToToken()));
            Check(refine.TotalMatches == 12 && refine.Options.Count == 5 && refine.Message == blocked.Message, "refine block carries the message, total and options");
            Check(refine.Options[0].Prompt == "transactions for John 1, MRN M1", "refined question replaces the search text with the chosen match");
            Check(refine.Options[0].Pick == "c|clientId|1" && refine.Options[0].RerunUrl == "/smart-search/results?pick=c%7CclientId%7C1", "option has a pick token and a re-run URL");
            var fallback = ApiPlanRefine.ToRefine(blocked, "billing please", _ => null);
            Check(fallback.Options[1].Prompt == "billing please (John 2, MRN M2)" && fallback.Options[1].RerunUrl is null, "question without the search text gets the choice appended; no URL when none is given");
        }
        {
            // boundary: exactly 5 matches still runs
            var five = Enumerable.Range(1, 5).Select(i => $$"""{"id":{{i}},"name":"Sam {{i}}","mrn":"M{{i}}"}""").ToArray();
            var invoker = new FakeInvoker((tool, _) => tool == "search_clients" ? Items(five) : Items("""{"amount":1}"""));
            var plan = Plan(TransactionsForName);
            validator.Validate(plan, allow);
            var result = await new ApiPlanExecutor(Registry(), invoker, limits).ExecuteAsync(plan, default);
            Check(!result.IsBlocked && result.Outputs[0].Rows.Count == 5 && invoker.Calls.Count == 6, "exactly 5 matches is allowed: 1 search + 5 calls");
        }
        {
            var eight = Enumerable.Range(1, 8).Select(i => $$"""{"id":{{i}},"name":"Eve {{i}}","mrn":"M{{i}}"}""").ToArray();
            var invoker = new FakeInvoker((tool, _) => tool == "search_clients" ? Items(eight) : Items("""{"amount":1}"""));
            var plan = Plan(TransactionsForName);
            validator.Validate(plan, allow);
            var result = await new ApiPlanExecutor(Registry(), invoker, new ApiPlanLimits { MaxForEach = 8, MaxConcurrency = 3 }).ExecuteAsync(plan, default);
            Check(!result.IsBlocked && result.Outputs[0].Rows.Count == 8, "the limit is configurable");
            Check(invoker.MaxParallel <= 3, "fan-out concurrency capped");
        }
        {
            var invoker = new FakeInvoker((tool, args) =>
            {
                if (tool == "search_clients") return Items("""{"id":1,"name":"A One"}""", """{"id":2,"name":"B Two"}""");
                if (args["clientId"]!.GetValue<long>() == 2) throw new InvalidOperationException("boom: contains private details");
                return Items("""{"amount":5}""");
            });
            var plan = Plan(TransactionsForName);
            validator.Validate(plan, allow);
            Exception? logged = null;
            var result = await new ApiPlanExecutor(Registry(), invoker, limits, (_, ex) => logged = ex).ExecuteAsync(plan, default);
            Check(result.IsPartial && result.Outputs[0].Rows.Count == 1 && result.Errors[0] == "get_transactions failed for B Two.", "one client's call fails → other rows still shown, short message");
            Check(logged is not null && !result.Errors[0].Contains("boom"), "exception details go to the log hook, not to the user");
        }
        {
            var invoker = new FakeInvoker((tool, _) => tool == "search_clients" ? Items() : Items("""{"amount":5}"""));
            var plan = Plan(TransactionsForName);
            validator.Validate(plan, allow);
            var result = await new ApiPlanExecutor(Registry(), invoker, limits).ExecuteAsync(plan, default);
            Check(result.Outputs[0].Rows.Count == 0 && invoker.Calls.Count == 1 && result.Notes.Any(n => n.Contains("returned no results")), "no matching client → no transaction calls, clear note");
        }
        {
            var invoker = new FakeInvoker((_, _) => throw new TimeoutException());
            var plan = Plan(TransactionsForName);
            validator.Validate(plan, allow);
            var result = await new ApiPlanExecutor(Registry(), invoker, limits).ExecuteAsync(plan, default);
            Check(result.IsPartial && result.Outputs[0].Rows.Count == 0 && result.Errors[0].StartsWith("search_clients failed"), "lookup fails → dependents skipped, partial result");
        }
        {
            var invoker = new FakeInvoker((tool, _) => tool == "search_clients" ? Items("""{"id":1,"name":"A"}""") : Items(Enumerable.Range(1, 40).Select(i => $$"""{"amount":{{i}}}""").ToArray()));
            var plan = Plan(TransactionsForName);
            validator.Validate(plan, allow);
            var result = await new ApiPlanExecutor(Registry(), invoker, new ApiPlanLimits { MaxRowsPerCall = 25, MaxTotalRows = 20 }).ExecuteAsync(plan, default);
            Check(result.Outputs[0].Rows.Count == 20 && result.Outputs[0].Truncated, "per-call and total row caps apply");
        }

        Console.WriteLine("\n== API plan: prompt");
        {
            var reg = Registry();
            var prompt = ApiPlanPrompt.BuildSystemPrompt(reg, new DateTime(2026, 11, 7));
            var schema = ApiPlanPrompt.BuildToolSchema(reg).ToJsonString();
            Check(prompt.Contains("search_clients") && prompt.Contains("get it from search_clients.clientId") && !prompt.Contains("delete_client"),
                "prompt lists read-only tools with their lookup hint, never side-effect tools");
            Check(schema.Contains("\"steps\"") && schema.Contains("get_transactions") && !schema.Contains("delete_client"), "input schema restricts the model to the allowed tools");
        }

        return failures;
    }
}
