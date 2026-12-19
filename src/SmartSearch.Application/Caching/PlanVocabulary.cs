using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using SmartSearch.Application.ApiPlanning;

namespace SmartSearch.Application.Caching;

/// <summary>
/// The words that may appear in a cached (masked) question. Anything else is replaced by {}.
/// Keep it generic: never add names, example patients or sample data.
/// </summary>
public static partial class PlanVocabulary
{
    private const string BuiltIn = """
        a an the of for to in on at by with from and or not no is are was were be been being do does did has have had
        me my our us we you your i it its this that these those there here
        show get give list find display see view open fetch pull bring check tell
        all any each every some only also please just
        what which who whom whose when where how many much more most less least than then
        last latest recent recently first top bottom next previous past current new old oldest newest
        between before after since until during within over under above below around about
        today yesterday tomorrow week weeks month months year years day days daily weekly monthly yearly quarter
        by per vs versus compare comparison average avg sum total count number highest lowest biggest smallest
        name named called record records detail details info information summary report reports history status
        completed complete pending open closed cancelled canceled unpaid paid overdue active inactive failed
        chart graph table cards card timeline trend kpi
        client clients patient patients customer customers employee employees staff user users member members
        visit visits appointment appointments encounter encounters session sessions
        transaction transactions payment payments invoice invoices bill bills billing balance balances
        refund refunds charge charges claim claims insurance copay
        medication medications prescription prescriptions note notes document documents
        service services provider providers
        """;

    public static IReadOnlySet<string> Default() =>
        new HashSet<string>(Split(BuiltIn), StringComparer.OrdinalIgnoreCase);

    /// <summary>Built-in words plus the words of your tool names, parameter names, outputs and descriptions.</summary>
    public static IReadOnlySet<string> From(ApiToolRegistry registry, IEnumerable<string>? extra = null)
    {
        var set = new HashSet<string>(Split(BuiltIn), StringComparer.OrdinalIgnoreCase);
        void AddText(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            foreach (var part in CamelBoundary().Split(text))
                foreach (Match w in LetterRun().Matches(part))
                    if (w.Value.Length >= 3) set.Add(w.Value.ToLowerInvariant());
        }

        foreach (var tool in registry.All)
        {
            AddText(tool.Name);
            AddText(tool.Description);
            AddText(tool.Entity);
            foreach (var p in tool.Params) { AddText(p.Name); AddText(p.Description); }
            foreach (var (name, output) in tool.Outputs) { AddText(name); AddText(output.Description); AddText(output.Label); }
        }

        if (extra is not null) foreach (var word in extra) AddText(word);
        return set;
    }

    /// <summary>
    /// A number that changes whenever a tool, parameter or output is added, removed or renamed.
    /// Use it as the registry version so old plans are never reused for a different tool set.
    /// </summary>
    public static int Fingerprint(ApiToolRegistry registry)
    {
        var sb = new StringBuilder();
        foreach (var tool in registry.All.OrderBy(t => t.Name, StringComparer.Ordinal))
        {
            sb.Append(tool.Name).Append('|').Append(tool.SideEffects).Append('|');
            foreach (var param in tool.Params.OrderBy(x => x.Name, StringComparer.Ordinal)) sb.Append(param.Name).Append(':').Append(param.Type).Append(',');
            sb.Append('|');
            foreach (var o in tool.Outputs.Keys.OrderBy(k => k, StringComparer.Ordinal)) sb.Append(o).Append(',');
            sb.Append(';');
        }
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()));
        return BitConverter.ToInt32(hash, 0);
    }

    private static IEnumerable<string> Split(string text) =>
        text.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries);

    [GeneratedRegex("(?<=[a-z])(?=[A-Z])|_")]
    private static partial Regex CamelBoundary();

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex LetterRun();
}
