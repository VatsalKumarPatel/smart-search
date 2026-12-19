using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SmartSearch.Application.ApiPlanning;

namespace SmartSearch.Application.Caching;

public sealed record PlanCacheHit(long EntryId, JsonNode Plan, float Similarity, bool Exact);

/// <summary>
/// Reuses plans for questions that mean the same thing, before any LLM call.
///
///   TryGetAsync:  mask the question, look for the same masked question (free), else embed it and look for a close one.
///   StoreAsync:   after the LLM's plan has been validated AND run successfully, keep it as a template.
///
/// Nothing from the user's data is stored: only the masked question and the plan with its values replaced by placeholders.
/// Permissions are not cached either; the reused plan still goes through the validator and the API, with the caller's token.
/// A cache failure never breaks a search: errors are reported to <c>onError</c> and the caller just calls the LLM.
/// </summary>
public sealed class PlanCache(
    QueryMasker masker,
    IEmbeddingClient embeddings,
    IPlanCacheStore store,
    Func<JsonNode, IEnumerable<JsonObject>> argContainers,
    PlanCacheOptions options,
    Action<Exception>? onError = null)
{
    public PlanCacheStats Stats { get; } = new();

    /// <param name="registryVersion">Use <see cref="PlanVocabulary.Fingerprint"/>; plans from another tool set are never reused.</param>
    public async Task<PlanCacheHit?> TryGetAsync(string question, int registryVersion, CancellationToken ct)
    {
        if (!options.Enabled) return null;

        var masked = masker.Mask(question);
        if (!masked.Cacheable)
        {
            Stats.CountSkipped();
            return null;
        }

        try
        {
            var exact = await store.FindByHashAsync(Hash(masked.Text), registryVersion, ct);
            if (exact is not null && exact.ValueCount == masked.Values.Count)
            {
                var plan = PlanTemplate.Instantiate(exact.TemplateJson, masked.Values);
                if (plan is not null) return await HitAsync(exact, plan, 1f, true, ct);
            }

            var vector = await embeddings.EmbedAsync(masked.Text, ct);
            Stats.CountEmbedding();

            var wanted = new HashSet<string>(masked.Words);
            foreach (var candidate in await store.FindNearestAsync(vector, registryVersion, 3, ct))
            {
                if (candidate.Similarity < options.MinSimilarity) break;   // best first, so the rest are lower
                if (candidate.Entry.ValueCount != masked.Values.Count) continue;
                if (Overlap(wanted, candidate.Entry.MaskedText) < options.MinWordOverlap) continue;

                var plan = PlanTemplate.Instantiate(candidate.Entry.TemplateJson, masked.Values);
                if (plan is null) continue;
                return await HitAsync(candidate.Entry, plan, candidate.Similarity, false, ct);
            }

            Stats.CountMiss();
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Stats.CountError();
            onError?.Invoke(ex);
            return null;
        }
    }

    /// <summary>Call only for plans that passed validation and ran without error.</summary>
    /// <returns>True when a new entry was saved.</returns>
    public async Task<bool> StoreAsync(string question, JsonNode plan, int registryVersion, CancellationToken ct)
    {
        if (!options.Enabled) return false;

        var masked = masker.Mask(question);
        var template = masked.Cacheable ? PlanTemplate.TryBuild(plan, masked, argContainers) : null;
        if (template is null)
        {
            Stats.CountSkipped();
            return false;
        }

        try
        {
            var hash = Hash(masked.Text);
            if (await store.FindByHashAsync(hash, registryVersion, ct) is not null) return false;

            var vector = await embeddings.EmbedAsync(masked.Text, ct);
            Stats.CountEmbedding();

            var saved = await store.SaveAsync(new NewPlanCacheEntry(masked.Text, hash, vector, template, registryVersion, masked.Values.Count), ct);
            if (saved) Stats.CountSaved();
            return saved;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Stats.CountError();
            onError?.Invoke(ex);
            return false;
        }
    }

    /// <summary>The user said the reused plan was wrong (re-asked, clicked "not what I meant"). Repeated signals switch the entry off.</summary>
    public async Task<bool> RejectAsync(long entryId, CancellationToken ct)
    {
        try
        {
            return await store.RejectAsync(entryId, options.MaxRejects, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Stats.CountError();
            onError?.Invoke(ex);
            return false;
        }
    }

    private async Task<PlanCacheHit> HitAsync(PlanCacheEntry entry, JsonNode plan, float similarity, bool exact, CancellationToken ct)
    {
        try
        {
            await store.RecordHitAsync(entry.Id, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            onError?.Invoke(ex);    // the hit still counts; only the counter on the row was missed
        }

        Stats.CountHit();
        return new PlanCacheHit(entry.Id, plan, similarity, exact);
    }

    private static double Overlap(HashSet<string> wanted, string storedMaskedText)
    {
        var stored = storedMaskedText.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w != "{}").ToHashSet();
        var union = wanted.Union(stored).Count();
        return union == 0 ? 0 : (double)wanted.Intersect(stored).Count() / union;
    }

    internal static string Hash(string maskedText) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(maskedText))).ToLowerInvariant();
}

/// <summary>Glue for <see cref="ApiPlan"/>: where its arguments live, and conversion to and from JSON.</summary>
public static class ApiPlanCache
{
    /// <summary>steps[*].args</summary>
    public static IEnumerable<JsonObject> ArgContainers(JsonNode plan)
    {
        if (plan["steps"] is not JsonArray steps) yield break;
        foreach (var step in steps)
            if (step?["args"] is JsonObject args) yield return args;
    }

    public static JsonNode ToJson(ApiPlan plan) => JsonSerializer.SerializeToNode(plan)!;

    public static ApiPlan? FromJson(JsonNode node) => node.Deserialize<ApiPlan>();
}
