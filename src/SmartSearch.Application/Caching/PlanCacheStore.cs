namespace SmartSearch.Application.Caching;

public sealed class PlanCacheEntry
{
    public long Id { get; init; }
    public string MaskedText { get; init; } = "";
    public string TextHash { get; init; } = "";
    public float[] Embedding { get; init; } = [];
    public string TemplateJson { get; init; } = "";
    public int RegistryVersion { get; init; }
    public int ValueCount { get; init; }
    public int HitCount { get; set; }
    public int RejectCount { get; set; }
}

public sealed record NewPlanCacheEntry(string MaskedText, string TextHash, float[] Embedding, string TemplateJson, int RegistryVersion, int ValueCount);

public sealed record PlanCacheMatch(PlanCacheEntry Entry, float Similarity);

public interface IPlanCacheStore
{
    /// <summary>The closest entries for this registry version, best first.</summary>
    Task<IReadOnlyList<PlanCacheMatch>> FindNearestAsync(float[] embedding, int registryVersion, int top, CancellationToken ct);

    /// <summary>Entry whose masked question is exactly this one (skips the embedding call).</summary>
    Task<PlanCacheEntry?> FindByHashAsync(string textHash, int registryVersion, CancellationToken ct);

    /// <returns>False when the same masked question is already stored.</returns>
    Task<bool> SaveAsync(NewPlanCacheEntry entry, CancellationToken ct);

    Task RecordHitAsync(long id, CancellationToken ct);

    /// <summary>The user showed the cached plan was wrong. After <paramref name="maxRejects"/> signals the entry is switched off.</summary>
    /// <returns>True when the entry is now off.</returns>
    Task<bool> RejectAsync(long id, int maxRejects, CancellationToken ct);
}

/// <summary>
/// Exact nearest-neighbour search in memory. Fine up to a few hundred thousand short questions
/// (512 floats each; a search is one pass over them). Also the index inside <see cref="SqlServerPlanCacheStore"/>.
/// </summary>
public sealed class InMemoryPlanCacheStore : IPlanCacheStore
{
    private readonly object _gate = new();
    private readonly List<PlanCacheEntry> _entries = [];
    private long _nextId;

    public int Count
    {
        get { lock (_gate) return _entries.Count; }
    }

    public Task<IReadOnlyList<PlanCacheMatch>> FindNearestAsync(float[] embedding, int registryVersion, int top, CancellationToken ct)
    {
        PlanCacheEntry[] snapshot;
        lock (_gate) snapshot = _entries.Where(e => e.RegistryVersion == registryVersion).ToArray();

        // Score outside the lock: entries other than the counters never change.
        IReadOnlyList<PlanCacheMatch> best = snapshot
            .Select(e => new PlanCacheMatch(e, VectorMath.Dot(embedding, e.Embedding)))
            .OrderByDescending(m => m.Similarity)
            .Take(Math.Max(1, top))
            .ToList();
        return Task.FromResult(best);
    }

    public Task<PlanCacheEntry?> FindByHashAsync(string textHash, int registryVersion, CancellationToken ct)
    {
        lock (_gate)
            return Task.FromResult(_entries.FirstOrDefault(e => e.TextHash == textHash && e.RegistryVersion == registryVersion));
    }

    public Task<bool> SaveAsync(NewPlanCacheEntry entry, CancellationToken ct)
    {
        lock (_gate)
        {
            if (_entries.Any(e => e.TextHash == entry.TextHash && e.RegistryVersion == entry.RegistryVersion)) return Task.FromResult(false);
            _entries.Add(Create(++_nextId, entry));
            return Task.FromResult(true);
        }
    }

    public Task RecordHitAsync(long id, CancellationToken ct)
    {
        lock (_gate)
        {
            var entry = _entries.FirstOrDefault(e => e.Id == id);
            if (entry is not null) entry.HitCount++;
        }
        return Task.CompletedTask;
    }

    public Task<bool> RejectAsync(long id, int maxRejects, CancellationToken ct)
    {
        lock (_gate)
        {
            var entry = _entries.FirstOrDefault(e => e.Id == id);
            if (entry is null) return Task.FromResult(false);
            entry.RejectCount++;
            if (entry.RejectCount < maxRejects) return Task.FromResult(false);
            _entries.Remove(entry);
            return Task.FromResult(true);
        }
    }

    /// <summary>Adds an entry that already has an id (loaded from the database).</summary>
    public void Add(long id, NewPlanCacheEntry entry)
    {
        lock (_gate)
        {
            _entries.Add(Create(id, entry));
            if (id > _nextId) _nextId = id;
        }
    }

    public void ReplaceAll(IEnumerable<PlanCacheEntry> entries)
    {
        var list = entries.ToList();
        lock (_gate)
        {
            _entries.Clear();
            _entries.AddRange(list);
            _nextId = Math.Max(_nextId, list.Count == 0 ? 0 : list.Max(e => e.Id));
        }
    }

    private static PlanCacheEntry Create(long id, NewPlanCacheEntry e) => new()
    {
        Id = id,
        MaskedText = e.MaskedText,
        TextHash = e.TextHash,
        Embedding = e.Embedding,
        TemplateJson = e.TemplateJson,
        RegistryVersion = e.RegistryVersion,
        ValueCount = e.ValueCount,
    };
}
