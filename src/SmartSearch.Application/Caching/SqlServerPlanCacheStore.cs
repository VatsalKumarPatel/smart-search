using System.Data;
using System.Data.Common;

namespace SmartSearch.Application.Caching;

/// <summary>Opens a connection to the database that holds ss.PlanCache. It needs write access (not the read-only replica).</summary>
public interface IPlanCacheConnectionFactory
{
    DbConnection Create();
}

public sealed class SqlServerPlanCacheOptions
{
    /// <summary>How often each app instance reloads the table, to pick up entries saved by other instances.</summary>
    public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromMinutes(5);
}

/// <summary>
/// Stores entries in ss.PlanCache (Database/005_SmartSearch_PlanCache.sql). Works on any SQL Server version:
/// embeddings are plain varbinary and the search runs in memory in each app instance.
/// When you are on SQL Server 2025 you can swap the search for its native vector type behind the same interface.
/// </summary>
public sealed class SqlServerPlanCacheStore(
    IPlanCacheConnectionFactory connections,
    SqlServerPlanCacheOptions options,
    TimeProvider? clock = null) : IPlanCacheStore
{
    private readonly InMemoryPlanCacheStore _index = new();
    private readonly SemaphoreSlim _loadGate = new(1, 1);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private DateTimeOffset? _loadedAt;

    public async Task<IReadOnlyList<PlanCacheMatch>> FindNearestAsync(float[] embedding, int registryVersion, int top, CancellationToken ct)
    {
        await EnsureLoadedAsync(ct);
        return await _index.FindNearestAsync(embedding, registryVersion, top, ct);
    }

    public async Task<PlanCacheEntry?> FindByHashAsync(string textHash, int registryVersion, CancellationToken ct)
    {
        await EnsureLoadedAsync(ct);
        return await _index.FindByHashAsync(textHash, registryVersion, ct);
    }

    public async Task<bool> SaveAsync(NewPlanCacheEntry entry, CancellationToken ct)
    {
        await EnsureLoadedAsync(ct);
        if (await _index.FindByHashAsync(entry.TextHash, entry.RegistryVersion, ct) is not null) return false;

        long id;
        await using (var conn = connections.Create())
        {
            await conn.OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText =
                "INSERT INTO ss.PlanCache (MaskedText, TextHash, Embedding, Dimensions, TemplateJson, RegistryVersion, ValueCount) " +
                "OUTPUT INSERTED.Id VALUES (@text, @hash, @embedding, @dims, @template, @version, @values)";
            AddParam(cmd, "@text", entry.MaskedText, DbType.String);
            AddParam(cmd, "@hash", entry.TextHash, DbType.AnsiStringFixedLength);
            AddParam(cmd, "@embedding", VectorMath.ToBytes(entry.Embedding), DbType.Binary);
            AddParam(cmd, "@dims", entry.Embedding.Length, DbType.Int32);
            AddParam(cmd, "@template", entry.TemplateJson, DbType.String);
            AddParam(cmd, "@version", entry.RegistryVersion, DbType.Int32);
            AddParam(cmd, "@values", entry.ValueCount, DbType.Int32);
            try
            {
                id = System.Convert.ToInt64(await cmd.ExecuteScalarAsync(ct));
            }
            catch (DbException ex) when (ex.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase))
            {
                return false;   // another instance saved the same question first
            }
        }

        _index.Add(id, entry);
        return true;
    }

    public async Task RecordHitAsync(long id, CancellationToken ct)
    {
        await _index.RecordHitAsync(id, ct);
        await ExecuteAsync("UPDATE ss.PlanCache SET HitCount = HitCount + 1, LastHitUtc = SYSUTCDATETIME() WHERE Id = @id", id, null, ct);
    }

    public async Task<bool> RejectAsync(long id, int maxRejects, CancellationToken ct)
    {
        var off = await _index.RejectAsync(id, maxRejects, ct);
        await ExecuteAsync(
            "UPDATE ss.PlanCache SET RejectCount = RejectCount + 1, " +
            "IsDisabled = CASE WHEN RejectCount + 1 >= @max THEN 1 ELSE 0 END WHERE Id = @id", id, maxRejects, ct);
        return off;
    }

    private async Task ExecuteAsync(string sql, long id, int? max, CancellationToken ct)
    {
        await using var conn = connections.Create();
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        AddParam(cmd, "@id", id, DbType.Int64);
        if (max is { } m) AddParam(cmd, "@max", m, DbType.Int32);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private async Task EnsureLoadedAsync(CancellationToken ct)
    {
        if (IsFresh()) return;

        await _loadGate.WaitAsync(ct);
        try
        {
            if (IsFresh()) return;

            var rows = new List<PlanCacheEntry>();
            await using var conn = connections.Create();
            await conn.OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText =
                "SELECT Id, MaskedText, TextHash, Embedding, TemplateJson, RegistryVersion, ValueCount, HitCount, RejectCount " +
                "FROM ss.PlanCache WHERE IsDisabled = 0";
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                rows.Add(new PlanCacheEntry
                {
                    Id = reader.GetInt64(0),
                    MaskedText = reader.GetString(1),
                    TextHash = reader.GetString(2),
                    Embedding = VectorMath.FromBytes((byte[])reader.GetValue(3)),
                    TemplateJson = reader.GetString(4),
                    RegistryVersion = reader.GetInt32(5),
                    ValueCount = reader.GetInt32(6),
                    HitCount = reader.GetInt32(7),
                    RejectCount = reader.GetInt32(8),
                });
            }

            _index.ReplaceAll(rows);
            _loadedAt = _clock.GetUtcNow();
        }
        finally
        {
            _loadGate.Release();
        }
    }

    private bool IsFresh() => _loadedAt is { } at && _clock.GetUtcNow() - at < options.RefreshInterval;

    private static void AddParam(DbCommand cmd, string name, object value, DbType type)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.DbType = type;
        p.Value = value;
        cmd.Parameters.Add(p);
    }
}
