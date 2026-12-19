namespace SmartSearch.Application.Caching;

public sealed class PlanCacheOptions
{
    /// <summary>Turn the whole cache off (every lookup misses, nothing is stored) without removing it from DI.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Cosine similarity needed to reuse a stored plan. Start high; lower it only after watching real hits.</summary>
    public double MinSimilarity { get; set; } = 0.92;

    /// <summary>
    /// Second guard: the two masked questions must share this share of their words (Jaccard).
    /// "transactions for {}" and "refunds for {}" are close for an embedding but need different tools.
    /// </summary>
    public double MinWordOverlap { get; set; } = 0.6;

    /// <summary>Questions with more unknown values than this are not cached (probably free text).</summary>
    public int MaxValues { get; set; } = 4;

    /// <summary>A single value (a name) longer than this many words is treated as free text and not cached.</summary>
    public int MaxValueWords { get; set; } = 4;

    public int MaxQuestionLength { get; set; } = 200;

    /// <summary>After this many "not what I meant" signals an entry is switched off.</summary>
    public int MaxRejects { get; set; } = 2;
}

/// <summary>Counters for tuning. Hit rate = Hits / (Hits + Misses).</summary>
public sealed class PlanCacheStats
{
    private long _hits, _misses, _skipped, _saved, _embeddings, _errors;

    internal void CountHit() => Interlocked.Increment(ref _hits);
    internal void CountMiss() => Interlocked.Increment(ref _misses);
    internal void CountSkipped() => Interlocked.Increment(ref _skipped);
    internal void CountSaved() => Interlocked.Increment(ref _saved);
    internal void CountEmbedding() => Interlocked.Increment(ref _embeddings);
    internal void CountError() => Interlocked.Increment(ref _errors);

    public PlanCacheStatsSnapshot Snapshot() => new(
        Interlocked.Read(ref _hits), Interlocked.Read(ref _misses), Interlocked.Read(ref _skipped),
        Interlocked.Read(ref _saved), Interlocked.Read(ref _embeddings), Interlocked.Read(ref _errors));
}

public sealed record PlanCacheStatsSnapshot(long Hits, long Misses, long Skipped, long Saved, long EmbeddingCalls, long Errors)
{
    public double HitRate => Hits + Misses == 0 ? 0 : (double)Hits / (Hits + Misses);
}
