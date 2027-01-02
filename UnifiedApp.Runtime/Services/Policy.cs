using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Cryptography;

// Synthetic profile picker only. Replace the issuer with real identity and
// partner membership checks before connecting a data source.
public record Persona(string Partner, string Role, string Patient);
public sealed class DemoSessions(IMemoryCache cache)
{
    public static readonly string[] Roles = ["Administrator", "Physician", "Nurse", "Receptionist", "Billing", "Auditor"];
    public string? Issue(Persona profile)
    {
        if (profile.Partner is not ("Hospital" or "Clinic" or "Diagnostics") ||
            !Roles.Contains(profile.Role) || profile.Patient is not ("P001" or "P002")) return null;
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        cache.Set(token, profile, TimeSpan.FromHours(2));
        return token;
    }

    public bool Active(HttpContext http) =>
        cache.Get<Persona>(http.Request.Headers.Authorization.ToString()[7..]) is not null;

    public async Task Authorize(HttpContext http, RequestDelegate next)
    {
        var path = http.Request.Path;
        if (path.StartsWithSegments("/api") || path.StartsWithSegments("/views") ||
            path.StartsWithSegments("/events") || path.StartsWithSegments("/settings"))
        {
            http.Response.Headers.CacheControl = "no-store";
            var header = http.Request.Headers.Authorization.ToString();
            if (!header.StartsWith("Bearer ", StringComparison.Ordinal) ||
                cache.Get<Persona>(header[7..]) is not { } identity)
            {
                http.Response.StatusCode = 401;
                return;
            }
            http.Items[typeof(Persona)] = identity;
        }
        await next(http);
    }
}

public record Access(bool View, bool Create, bool Edit, bool Delete, string Detail);
public record Field(string Code, string Label, string Kind, bool Visible, bool Required,
    int Order, int MaxLength, string[] Choices);
public record PartnerConfig(bool Enabled, bool AllowDelete, int PageSize, bool Compact, bool Striped);
public record Settings(int Version, PartnerConfig PartnerConfigs, Dictionary<string, Access> SecurityMatrix,
    string Name, string Detail, Field[] DataDictionary);
public record PageContext(PageDefinition Page, int Version, bool Enabled, Access Access,
    int PageSize, Field[] Fields, string DisplayKey, bool Compact, bool Striped);

// One lock per synthetic partner/page protects version checks, updates and reads.
public sealed class PolicyState(Settings initial)
{
    public Settings Settings { get; private set; } = initial;
    string displayKey = Guid.NewGuid().ToString("N");
    readonly Dictionary<string, PageContext> effective = new();
    public (bool Enabled, bool View, int Version) Menu(string role)
    {
        lock (this) return (Settings.PartnerConfigs.Enabled,
            role == "Administrator" || Settings.SecurityMatrix[role].View, Settings.Version);
    }
    public PageContext Resolve(PageDefinition page, string role)
    {
        lock (this)
        {
            if (effective.TryGetValue(role, out var cached)) return cached;
            var s = Settings;
            var config = s.PartnerConfigs;
            var a = role == "Administrator" ? new Access(true,true,true,true,"write") : s.SecurityMatrix[role];
            a = a with { Delete = a.Delete && config.AllowDelete, Create = a.Create && a.Detail == "write" };
            return effective[role] = new(page with { Name = s.Name, Detail = a.Detail == "hidden" ? "" : s.Detail },
                s.Version, config.Enabled, a, config.PageSize,
                s.DataDictionary.Where(f => f.Visible).OrderBy(f => f.Order).ToArray(), displayKey, config.Compact, config.Striped);
        }
    }

    public IActionResult Replace(Settings s)
    {
        lock (this)
        {
            if (s.Version != Settings.Version) return new ConflictResult();
            static bool Label(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 60;
            if (s.PartnerConfigs is not { PageSize: >= 1 and <= 50 } ||
                !Label(s.Name) || !Label(s.Detail) || s.SecurityMatrix is null ||
                s.SecurityMatrix.Count != Settings.SecurityMatrix.Count ||
                Settings.SecurityMatrix.Keys.Any(k => s.SecurityMatrix.GetValueOrDefault(k)?.Detail is not ("hidden" or "read" or "write")) ||
                s.DataDictionary is null || s.DataDictionary.Length != Settings.DataDictionary.Length)
                return new BadRequestResult();
            foreach (var original in Settings.DataDictionary)
            {
                var f = s.DataDictionary.FirstOrDefault(x => x?.Code == original.Code);
                if (f is null || f.Kind != original.Kind || !Label(f.Label) || f.Required && !f.Visible ||
                    f.MaxLength is < 1 or > 100 || f.Kind != "text" && f.MaxLength != original.MaxLength || f.Order is < 1 or > 100 || f.Choices is null ||
                    !original.Choices.SequenceEqual(f.Choices)) return new BadRequestResult();
            }
            Settings = s with { Version = s.Version + 1 };
            displayKey = Guid.NewGuid().ToString("N");
            effective.Clear();
            return new OkObjectResult(Settings);
        }
    }
}

public sealed class PageContextResolver(PageDefinition[] pages, IWebHostEnvironment env)
{
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string,string), PolicyState> states = new();
    readonly Dictionary<string,PageDefinition> index = pages.ToDictionary(x => x.Key);
    public PageContext? Resolve(Persona user, string key) => index.TryGetValue(key, out var page)
        ? State(user, key).Resolve(page, user.Role) : null;
    public PolicyState State(Persona user, string key) => states.GetOrAdd((user.Partner,key),
        _ => new PolicyState(Seed(user.Partner, index[key])));

    Settings Seed(string partner, PageDefinition page)
    {
        var billing = env.ApplicationName == "Billing";
        var clinical = env.ApplicationName is "Medical" or "Clinical";
        var matrix = new Dictionary<string, Access>
        {
            ["Physician"] = new(!billing, clinical, clinical, false, "write"),
            ["Nurse"] = new(!billing, clinical, clinical, false, "write"),
            ["Receptionist"] = new(!billing && page.Key != "prescriptions", false, false, false, "hidden"),
            ["Billing"] = new(!clinical, billing, billing, false, "write"),
            ["Auditor"] = new(true, false, false, false, "read")
        };
        var hospital = partner == "Hospital";
        var clinic = partner == "Clinic";
        return new(1, new(!(partner == "Diagnostics" && page.Key == "refunds"), hospital, hospital ? 5 : 3, clinic, !hospital),
            matrix, hospital ? page.Name : (clinic ? "Clinic " : "Lab ") + page.Name.ToLowerInvariant(), page.Detail,
            [
                new("text1", hospital ? "Insurance reference" : clinic ? "Membership ID" : "Specimen ID",
                    "text", true, false, 1, 40, []),
                new("ddl1", hospital ? "Coverage" : "Priority", "select", !clinic, false, 2, 60,
                    hospital ? ["Private", "Public"] : ["Routine", "Urgent"]),
                new("date1", hospital ? "Policy expiry" : "Review date", "date", !hospital, false, 3, 10, [])
            ]);
    }
}

[ApiController]
public sealed class ConfigurationController(DemoSessions sessions, PageDefinition[] pages, PageContextResolver resolver) : ControllerBase
{
    [HttpPost("/demo/session")]
    public IActionResult Issue(Persona profile)
    {
        Response.Headers.CacheControl = "no-store";
        if (sessions.Issue(profile) is not { } token) return BadRequest();
        var entries = pages.Select(p => (Page:p, Policy:resolver.State(profile,p.Key).Menu(profile.Role)))
            .Where(c => profile.Role == "Administrator" || c.Policy.Enabled && c.Policy.View)
            .Select(c => new { c.Page.Key, c.Page.Title, c.Page.Primary, c.Page.RazorOnly, focus = c.Page.Statuses[0], c.Policy.Enabled, c.Policy.Version });
        return Ok(new { token, pages = entries });
    }

    [HttpGet("/api/{collection}/context")]
    public IActionResult ContextForPage() => Ok(HttpContext.Context());

    // A worker may retain the two presentation booleans only. No role,
    // labels, partner identifiers or business values enter its cache.
    [HttpGet("/api/{collection}/display")]
    public IActionResult Display()
    {
        var user = HttpContext.Identity();
        var key = HttpContext.Context().Page.Key;
        var state = resolver.State(user,key);
        lock (state)
        {
            var current = resolver.Resolve(user,key)!;
            if (!current.Enabled || !current.Access.View) return StatusCode(403);
            var flags = state.Settings.PartnerConfigs;
            return Ok(new { current.DisplayKey, flags.Compact, flags.Striped });
        }
    }

    [HttpGet("/settings/{key}"), HttpPut("/settings/{key}")]
    public IActionResult Configure(string key, [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] Settings? settings = null)
    {
        var profile = HttpContext.Identity();
        if (profile.Role != "Administrator") return StatusCode(403);
        if (!pages.Any(p => p.Key == key)) return NotFound();
        var state = resolver.State(profile,key);
        if (HttpMethods.IsGet(Request.Method)) return Ok(state.Settings);
        return settings is null ? BadRequest() : state.Replace(settings);
    }
}
