using System.Text;
using System.Text.Json.Nodes;
using SmartSearch.Application.ApiPlanning;
using SmartSearch.Application.Caching;
using SmartSearch.Application.Dynamic;

// Tests for the plan cache: masking, plan templates, similarity lookup, safety guards, failure handling.
// No AWS and no database: a hashing embedder and the in-memory store stand in for Titan and SQL Server.

internal sealed class HashEmbeddingClient : IEmbeddingClient
{
    private const int Dims = 1024;
    public int Calls { get; private set; }

    /// <summary>Bag of words: questions that share words get a high cosine similarity.</summary>
    public Task<float[]> EmbedAsync(string text, CancellationToken ct)
    {
        Calls++;
        var v = new float[Dims];
        foreach (var token in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            uint h = 2166136261;
            foreach (var b in Encoding.UTF8.GetBytes(token)) { h ^= b; h *= 16777619; }
            v[(int)(h % Dims)] += 1f;
        }
        return Task.FromResult(VectorMath.Normalize(v));
    }
}

internal sealed class ThrowingEmbeddingClient : IEmbeddingClient
{
    public Task<float[]> EmbedAsync(string text, CancellationToken ct) => throw new InvalidOperationException("embedding service down");
}

internal sealed class StubBedrockInvoker(string response) : IBedrockInvoker
{
    public string? LastModel { get; private set; }
    public string? LastBody { get; private set; }

    public Task<string> InvokeAsync(string modelId, string jsonBody, CancellationToken ct)
    {
        LastModel = modelId;
        LastBody = jsonBody;
        return Task.FromResult(response);
    }
}

internal static class PlanCacheTests
{
    private const string TxPlan = """
        {"steps":[{"id":"c","tool":"search_clients","args":{"name":"vatsal"}},
                  {"id":"t","tool":"get_transactions","forEach":"c","args":{"clientId":{"$item":"clientId"}}}],
         "output":[{"show":"t"}]}
        """;

    private static JsonNode Node(string json) => JsonNode.Parse(json)!;

    public static async Task<int> RunAsync()
    {
        var failures = 0;
        void Check(bool ok, string what)
        {
            Console.WriteLine($"  {(ok ? "PASS" : "FAIL")}  {what}");
            if (!ok) failures++;
        }

        var vocab = PlanVocabulary.Default();
        var options = new PlanCacheOptions();
        var masker = new QueryMasker(vocab, options);

        PlanCache Make(IPlanCacheStore store, IEmbeddingClient embeddings, PlanCacheOptions? o = null, Action<Exception>? onError = null)
        {
            var opts = o ?? new PlanCacheOptions();
            return new PlanCache(new QueryMasker(vocab, opts), embeddings, store, ApiPlanCache.ArgContainers, opts, onError);
        }

        Console.WriteLine("\n== Plan cache: masking");
        {
            var m = masker.Mask("transactions for John Smith");
            Check(m.Cacheable && m.Text == "transactions for {}" && m.Values.SequenceEqual(new[] { "John Smith" }), "a name becomes {} and is kept as the value");

            m = masker.Mask("Show transactions for vatsal");
            Check(m.Text == "show transactions for {}" && m.Values.SequenceEqual(new[] { "vatsal" }), "the first word may be capitalised; a lower-case unknown word is still masked");

            m = masker.Mask("John's transactions");
            Check(m.Text == "{} transactions" && m.Values.SequenceEqual(new[] { "John" }), "possessive is removed from the value");

            m = masker.Mask("transactions for the lady with diabetes");
            Check(m.Cacheable && !m.Text.Contains("lady") && !m.Text.Contains("diabetes") && m.Values.Count == 2,
                "free text is masked word by word: unknown words can never reach the cache");

            m = masker.Mask("visits for client 100245");
            Check(m.Text == "visits for client {}" && m.Values.SequenceEqual(new[] { "100245" }), "ids and numbers are values");

            m = masker.Mask("transactions for \"Mary Ann O'Neil\"");
            Check(m.Text == "transactions for {}" && m.Values.SequenceEqual(new[] { "Mary Ann O'Neil" }), "quoted text is one value");

            m = masker.Mask("payments for ann@example.com");
            Check(m.Text == "payments for {}" && m.Values.SequenceEqual(new[] { "ann@example.com" }), "e-mail addresses are values");

            Check(!masker.Mask("transactions for Ann, Bob, Cy, Dee and Eve").Cacheable, "too many values: not cached");
            Check(!masker.Mask("transactions for Ann Marie Louise Van Der Berg").Cacheable, "a very long 'name' is treated as free text: not cached");
            Check(!masker.Mask("John Smith").Cacheable, "no known words: not cached");
            Check(!masker.Mask("   ").Cacheable && !masker.Mask(new string('a', 300)).Cacheable, "empty and very long questions are not cached");
        }

        Console.WriteLine("\n== Plan cache: templates");
        {
            var masked = masker.Mask("transactions for vatsal");
            var template = PlanTemplate.TryBuild(Node(TxPlan), masked, ApiPlanCache.ArgContainers);
            Check(template is not null && template.Contains("$param") && !template.Contains("vatsal") && template.Contains("$item"),
                "the name becomes a placeholder; the link between steps ($item) stays");

            var plan = PlanTemplate.Instantiate(template!, new[] { "John Smith" });
            Check(plan?["steps"]?[0]?["args"]?["name"]?.GetValue<string>() == "John Smith"
                  && plan["steps"]![1]!["args"]!["clientId"]!["$item"]!.GetValue<string>() == "clientId",
                "a new value goes into the placeholder");
            Check(PlanTemplate.Instantiate(template!, Array.Empty<string>()) is null, "the wrong number of values gives no plan");

            var computed = Node("""{"steps":[{"id":"c","tool":"search_clients","args":{"name":"vatsal","from":"2026-11-01"}}],"output":[]}""");
            Check(PlanTemplate.TryBuild(computed, masked, ApiPlanCache.ArgContainers) is null,
                "a value the model made up (a computed date) makes the plan not cacheable");

            var withWord = Node("""{"steps":[{"id":"c","tool":"search_clients","args":{"name":"vatsal","status":"completed"}}],"output":[]}""");
            var t2 = PlanTemplate.TryBuild(withWord, masker.Mask("completed transactions for vatsal"), ApiPlanCache.ArgContainers);
            Check(t2 is not null && t2.Contains("\"status\":\"completed\"") && !t2.Contains("vatsal"), "a known word from the question (a status) stays as it is");

            var idPlan = Node("""{"steps":[{"id":"v","tool":"get_visits","args":{"clientId":100245}}],"output":[]}""");
            var t3 = PlanTemplate.TryBuild(idPlan, masker.Mask("visits for client 100245"), ApiPlanCache.ArgContainers);
            Check(t3 is not null && t3.Contains("\"as\":\"number\""), "a number from the question becomes a number placeholder");
            Check(PlanTemplate.Instantiate(t3!, new[] { "7" })?["steps"]?[0]?["args"]?["clientId"]?.GetValue<long>() == 7, "and a number goes back in as a number");
            Check(PlanTemplate.Instantiate(t3!, new[] { "abc" }) is null, "a non-number cannot fill a number placeholder");
        }

        Console.WriteLine("\n== Plan cache: lookup");
        {
            var store = new InMemoryPlanCacheStore();
            var emb = new HashEmbeddingClient();
            var cache = Make(store, emb);

            Check(await cache.StoreAsync("transactions for vatsal", Node(TxPlan), 1, default) && store.Count == 1, "a validated plan is stored");
            Check(emb.Calls == 1, "storing costs one embedding call");

            var hit = await cache.TryGetAsync("Transactions for Priya Shah", 1, default);
            var asPlan = hit is null ? null : ApiPlanCache.FromJson(hit.Plan);
            Check(hit is { Exact: true } && asPlan?.Steps[0].Args["name"]?.GetValue<string>() == "Priya Shah" && asPlan.Steps[1].ForEach == "c",
                "the same question with another name reuses the plan with the new name");
            Check(emb.Calls == 1, "an identical masked question is found without any embedding call");

            Check(!await cache.StoreAsync("transactions for someone", Node(TxPlan), 1, default) && emb.Calls == 1, "storing the same masked question twice does nothing");

            Check(await cache.TryGetAsync("transactions for Priya", 2, default) is null, "a plan made for another tool-set version is never reused");

            var stats = cache.Stats.Snapshot();
            Check(stats is { Hits: 1, Misses: 1, Saved: 1 } && Math.Abs(stats.HitRate - 0.5) < 1e-9, "stats count hits, misses and saves");
        }

        {
            var loose = new PlanCacheOptions { MinSimilarity = 0.8 };
            var store = new InMemoryPlanCacheStore();
            var cache = Make(store, new HashEmbeddingClient(), loose);
            await cache.StoreAsync("transactions for vatsal", Node(TxPlan), 1, default);

            var hit = await cache.TryGetAsync("show transactions for Priya", 1, default);
            Check(hit is { Exact: false } && hit.Similarity >= 0.8f
                  && ApiPlanCache.FromJson(hit.Plan)?.Steps[0].Args["name"]?.GetValue<string>() == "Priya",
                "a reworded question finds the plan through similarity");

            Check(await cache.TryGetAsync("transactions for Ann Lee in Boston", 1, default) is null,
                "a question with a different number of values never reuses the plan, even if it is similar");
        }

        {
            var tight = new PlanCacheOptions { MinSimilarity = 0.5, MinWordOverlap = 0.6 };
            var cache = Make(new InMemoryPlanCacheStore(), new HashEmbeddingClient(), tight);
            await cache.StoreAsync("transactions for vatsal", Node(TxPlan), 1, default);
            Check(await cache.TryGetAsync("refunds for Priya", 1, default) is null,
                "close in meaning but a different topic: the word-overlap guard refuses it");
        }

        Console.WriteLine("\n== Plan cache: safety");
        {
            var store = new InMemoryPlanCacheStore();
            var emb = new HashEmbeddingClient();
            var cache = Make(store, emb);

            Check(await cache.TryGetAsync("John Smith", 1, default) is null && !await cache.StoreAsync("John Smith", Node(TxPlan), 1, default)
                  && cache.Stats.Snapshot().Skipped == 2 && emb.Calls == 0, "an uncacheable question never reaches the embedder or the store");

            var computed = Node("""{"steps":[{"id":"c","tool":"search_clients","args":{"name":"vatsal","from":"2026-11-01"}}],"output":[]}""");
            Check(!await cache.StoreAsync("transactions for vatsal", computed, 1, default) && store.Count == 0, "a plan with a computed value is not stored");
            Check(emb.Calls == 0, "and not embedded either");
        }

        {
            var store = new InMemoryPlanCacheStore();
            var cache = Make(store, new HashEmbeddingClient(), new PlanCacheOptions { MaxRejects = 2 });
            await cache.StoreAsync("transactions for vatsal", Node(TxPlan), 1, default);
            var hit = await cache.TryGetAsync("transactions for Priya", 1, default);
            Check(hit is not null, "entry is found");
            var first = await cache.RejectAsync(hit!.EntryId, default);
            var second = await cache.RejectAsync(hit.EntryId, default);
            Check(!first && second && store.Count == 0 && await cache.TryGetAsync("transactions for Priya", 1, default) is null,
                "after two 'not what I meant' signals the entry is switched off");
        }

        {
            var errors = new List<Exception>();
            var cache = Make(new InMemoryPlanCacheStore(), new ThrowingEmbeddingClient(), onError: errors.Add);
            Check(!await cache.StoreAsync("transactions for vatsal", Node(TxPlan), 1, default), "if the embedding service fails, storing just does not happen");
            Check(await cache.TryGetAsync("transactions for vatsal", 1, default) is null && errors.Count == 2 && cache.Stats.Snapshot().Errors == 2,
                "if it fails during a lookup, the caller gets a miss (and calls the LLM); the error is reported");
        }

        {
            var emb = new HashEmbeddingClient();
            var cache = Make(new InMemoryPlanCacheStore(), emb, new PlanCacheOptions { Enabled = false });
            Check(!await cache.StoreAsync("transactions for vatsal", Node(TxPlan), 1, default)
                  && await cache.TryGetAsync("transactions for vatsal", 1, default) is null && emb.Calls == 0, "Enabled = false turns the cache off completely");
        }

        Console.WriteLine("\n== Plan cache: embeddings and vocabulary");
        {
            var invoker = new StubBedrockInvoker("""{"embedding":[3,4],"inputTextTokenCount":3}""");
            var client = new BedrockTitanEmbeddingClient(invoker, new TitanEmbeddingOptions());
            var v = await client.EmbedAsync("hello", default);
            Check(Math.Abs(v[0] - 0.6f) < 1e-5 && Math.Abs(v[1] - 0.8f) < 1e-5, "the Titan response is read and normalised");
            Check(invoker.LastModel == "amazon.titan-embed-text-v2:0" && invoker.LastBody!.Contains("\"inputText\":\"hello\"")
                  && invoker.LastBody.Contains("\"dimensions\":512") && invoker.LastBody.Contains("\"normalize\":true"), "the request asks Titan V2 for 512 normalised dimensions");

            var bad = new BedrockTitanEmbeddingClient(new StubBedrockInvoker("{}"), new TitanEmbeddingOptions());
            var threw = false;
            try { await bad.EmbedAsync("x", default); } catch (InvalidOperationException) { threw = true; }
            Check(threw, "a response without an embedding is an error");

            var a = VectorMath.Normalize(new[] { 1f, 2f, 3f });
            Check(Math.Abs(VectorMath.Dot(a, a) - 1f) < 1e-5 && VectorMath.Dot(a, new[] { 1f }) == -1f, "dot product of a unit vector is 1; different sizes never match");
            Check(VectorMath.FromBytes(VectorMath.ToBytes(a)).SequenceEqual(a), "vectors survive being stored as bytes");

            var registry = new ApiToolRegistry([new ApiToolDefinition { Name = "list_authorizations", Description = "Authorizations of one client." }]);
            var words = PlanVocabulary.From(registry);
            Check(words.Contains("authorizations") && !PlanVocabulary.Default().Contains("authorizations") && words.Contains("transactions"),
                "tool and field names are added to the vocabulary");

            var same = new ApiToolRegistry([new ApiToolDefinition { Name = "list_authorizations", Description = "other text" }]);
            var more = new ApiToolRegistry([new ApiToolDefinition { Name = "list_authorizations" }, new ApiToolDefinition { Name = "get_visits" }]);
            Check(PlanVocabulary.Fingerprint(registry) == PlanVocabulary.Fingerprint(same) && PlanVocabulary.Fingerprint(registry) != PlanVocabulary.Fingerprint(more),
                "the registry fingerprint changes when a tool is added or removed");
        }

        return failures;
    }
}
