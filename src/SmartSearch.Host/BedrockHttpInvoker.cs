using System.Net.Http.Headers;
using System.Text;
using SmartSearch.Application.Dynamic;

namespace SmartSearch.Host;

public sealed class BedrockOptions
{
    public string Region { get; set; } = "us-east-1";
    public string ModelId { get; set; } = "";
    /// <summary>Bedrock API key. Prefer env AWS_BEARER_TOKEN_BEDROCK or user-secrets; never commit it.</summary>
    public string? ApiKey { get; set; }
    public int MaxTokens { get; set; } = 2000;
    public bool UsePromptCache { get; set; }
}

/// <summary>InvokeModel over HTTPS, authenticated with a Bedrock API key (bearer token). No AWS SDK needed.</summary>
public sealed class BedrockHttpInvoker(HttpClient http, BedrockOptions options) : IBedrockInvoker
{
    public async Task<string> InvokeAsync(string modelId, string jsonBody, CancellationToken ct)
    {
        var url = $"https://bedrock-runtime.{options.Region}.amazonaws.com/model/{Uri.EscapeDataString(modelId)}/invoke";
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var res = await http.SendAsync(req, ct);
        var text = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
            throw new HttpRequestException($"Bedrock returned {(int)res.StatusCode} {res.ReasonPhrase}: {text}");
        return text;
    }
}
