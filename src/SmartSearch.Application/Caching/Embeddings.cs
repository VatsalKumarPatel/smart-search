using System.Numerics;
using System.Text.Json.Nodes;
using SmartSearch.Application.Dynamic;

namespace SmartSearch.Application.Caching;

public interface IEmbeddingClient
{
    /// <summary>Returns a unit-length vector for the text.</summary>
    Task<float[]> EmbedAsync(string text, CancellationToken ct);
}

public sealed class TitanEmbeddingOptions
{
    public string ModelId { get; set; } = "amazon.titan-embed-text-v2:0";

    /// <summary>Titan Text Embeddings V2 supports 256, 512 and 1024. 512 is plenty for short questions and halves the storage.</summary>
    public int Dimensions { get; set; } = 512;
}

/// <summary>Amazon Titan Text Embeddings V2 through the same <see cref="IBedrockInvoker"/> the planner uses.</summary>
public sealed class BedrockTitanEmbeddingClient(IBedrockInvoker invoker, TitanEmbeddingOptions options) : IEmbeddingClient
{
    public async Task<float[]> EmbedAsync(string text, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["inputText"] = text,
            ["dimensions"] = options.Dimensions,
            ["normalize"] = true,
        }.ToJsonString();

        var raw = await invoker.InvokeAsync(options.ModelId, body, ct);
        var array = JsonNode.Parse(raw)?["embedding"] as JsonArray
                    ?? throw new InvalidOperationException("The embedding response has no 'embedding' array.");

        var vector = new float[array.Count];
        for (var i = 0; i < vector.Length; i++) vector[i] = (float)array[i]!.GetValue<double>();
        return VectorMath.Normalize(vector);
    }
}

public static class VectorMath
{
    /// <summary>Dot product. For unit-length vectors this is the cosine similarity. Different lengths never match.</summary>
    public static float Dot(float[] a, float[] b)
    {
        if (a.Length != b.Length || a.Length == 0) return -1f;

        var width = Vector<float>.Count;
        var acc = Vector<float>.Zero;
        var i = 0;
        for (; i <= a.Length - width; i += width) acc += new Vector<float>(a, i) * new Vector<float>(b, i);

        var sum = Vector.Sum(acc);
        for (; i < a.Length; i++) sum += a[i] * b[i];
        return sum;
    }

    public static float[] Normalize(float[] v)
    {
        double sum = 0;
        foreach (var x in v) sum += (double)x * x;
        if (sum <= 0) throw new InvalidOperationException("Cannot normalize a zero vector.");

        var norm = (float)Math.Sqrt(sum);
        var result = new float[v.Length];
        for (var i = 0; i < v.Length; i++) result[i] = v[i] / norm;
        return result;
    }

    /// <summary>float32, native (little-endian on x64/ARM64) byte order. This is what ss.PlanCache.Embedding holds.</summary>
    public static byte[] ToBytes(float[] v)
    {
        var bytes = new byte[v.Length * sizeof(float)];
        Buffer.BlockCopy(v, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    public static float[] FromBytes(byte[] bytes)
    {
        if (bytes.Length % sizeof(float) != 0) throw new ArgumentException("Embedding bytes are not a whole number of floats.", nameof(bytes));
        var v = new float[bytes.Length / sizeof(float)];
        Buffer.BlockCopy(bytes, 0, v, 0, bytes.Length);
        return v;
    }
}
