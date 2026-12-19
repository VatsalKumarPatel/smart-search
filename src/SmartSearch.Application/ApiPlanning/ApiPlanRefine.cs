using SmartSearch.Contracts.ViewModels;

namespace SmartSearch.Application.ApiPlanning;

/// <summary>
/// Turns a "too many matches" block into the <see cref="RefineSuggestions"/> the UI shows:
/// a message plus a few options. Each option has a refined question (used as plain text if there is no stored query)
/// and a pick token + re-run URL (preferred: re-runs the stored plan for that one record, no Bedrock call).
/// </summary>
public static class ApiPlanRefine
{
    public static RefineSuggestions ToRefine(ApiPlanBlock block, string question, Func<ApiPlanPick, string?> rerunUrl)
    {
        var options = block.Suggestions.Select(s => new RefineOption(
            Label: s.Label,
            Detail: s.Detail.Length > 0 ? s.Detail : null,
            Prompt: BuildPrompt(question, block.SearchText, s),
            Pick: s.Pick?.ToToken(),
            RerunUrl: s.Pick is null ? null : rerunUrl(s.Pick))).ToList();
        return new RefineSuggestions(block.Message, block.Count, options);
    }

    /// <summary>"transactions for john" + "John Smith" / "MRN 100245" -> "transactions for John Smith, MRN 100245".</summary>
    internal static string BuildPrompt(string question, string? searchText, ApiPlanSuggestion s)
    {
        var chosen = s.Detail.Length > 0 ? $"{s.Label}, {s.Detail}" : s.Label;
        if (!string.IsNullOrWhiteSpace(searchText) && question.Contains(searchText, StringComparison.OrdinalIgnoreCase))
            return question.Replace(searchText, chosen, StringComparison.OrdinalIgnoreCase);
        return $"{question} ({chosen})";
    }
}
