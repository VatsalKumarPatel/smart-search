using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using System.ComponentModel.DataAnnotations;

public record Entry(int Id, string Name, string? Detail, Dictionary<string,string> Fields, string Status, int Revision, DateTimeOffset Updated);
public sealed class Edit
{
    [Required, StringLength(70)] public string Name { get; init; } = "";
    [StringLength(100)] public string? Detail { get; init; }
    public Dictionary<string,string> Fields { get; init; } = new();
    public int Version { get; init; }
    [Required] public string Status { get; init; } = "";
    public int Revision { get; init; }
}

// One isolated, process-local store per host. The revision is both a concurrency
// token and a stream cursor. A delete also advances the cursor.
public sealed class Workspace(string collection, string[] statuses, bool money, string[] seed)
{
    readonly Dictionary<int, Entry> rows = seed.Select((line, i) =>
    {
        var fields = line.Split('|');
        return new Entry(i + 1, fields[0], fields[1], new(), statuses[i % statuses.Length],
            1, DateTimeOffset.UtcNow.AddMinutes(-12 * (i + 1)));
    }).ToDictionary(x => x.Id);
    readonly object gate = new();
    int next = seed.Length;
    int revision = 1;
    public string Epoch { get; } = Guid.NewGuid().ToString("N");
    public string Cursor => $"{Epoch}-{Volatile.Read(ref revision)}";
    static Entry Project(Entry row, PageContext context) => row with {
        Detail = context.Access.Detail == "hidden" ? null : row.Detail,
        Fields = row.Fields.Where(kv => context.Fields.Any(f => f.Code == kv.Key)).ToDictionary()
    };
    public Entry? Find(int id, PageContext context)
    {
        lock (gate) return rows.TryGetValue(id, out var row) ? Project(row,context) : null;
    }
    public object Snapshot(PageContext context)
    {
        lock (gate) return new { cursor = Cursor, rows = rows.Values.OrderByDescending(x => x.Updated).Select(r => Project(r,context)).ToArray() };
    }

    public IActionResult Write(PageContext context, int? id, Edit? input, int expected)
    {
        lock (gate)
        {
            if (id.HasValue)
            {
                if (!rows.TryGetValue(id.Value, out var old)) return new NotFoundResult();
                if (old.Revision != expected) return new ConflictResult();
            }
            if (input is null)
            {
                rows.Remove(id!.Value);
                revision++;
                return new NoContentResult();
            }
            var previous = rows.GetValueOrDefault(id ?? -1);
            var detail = input.Detail;
            if (context.Access.Detail != "write")
            {
                if (detail is not null || previous is null) return new StatusCodeResult(403);
                detail = previous.Detail;
            }
            if (string.IsNullOrWhiteSpace(detail)) return new BadRequestResult();
            if (input.Fields is null || input.Fields.Keys.Any(k => !context.Fields.Any(f => f.Code == k)))
                return new BadRequestResult();
            var values = new Dictionary<string,string>(previous?.Fields ?? new());
            foreach (var field in context.Fields)
            {
                var value = input.Fields.GetValueOrDefault(field.Code)?.Trim() ?? "";
                if (value.Length == 0 ? field.Required :
                    value.Length > field.MaxLength ||
                    field.Kind == "select" && !field.Choices.Contains(value) ||
                    field.Kind == "date" && !DateOnly.TryParseExact(value,"yyyy-MM-dd",
                        System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None,out _))
                    return new BadRequestObjectResult(new { field = field.Code });
                values[field.Code] = value;
            }
            if (!statuses.Contains(input.Status)) return new BadRequestResult();
            if (money && (!decimal.TryParse(detail, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var amount) || amount <= 0 || decimal.Round(amount, 2) != amount)) return new BadRequestResult();
            var key = id ?? ++next;
            var row = new Entry(key, input.Name.Trim(), detail.Trim(), values, input.Status,
                ++revision, DateTimeOffset.UtcNow);
            rows[key] = row;
            return id is null ? new CreatedResult($"/api/{collection}/{key}", Project(row,context)) : new OkObjectResult(Project(row,context));
        }
    }
}

public sealed class Catalog(PageDefinition[] pages, Dictionary<string,string[]> seeds,
    IWebHostEnvironment env, PageContextResolver resolver)
{
    readonly System.Collections.Concurrent.ConcurrentDictionary<(string,string,string),Workspace> stores = new();
    (string,string,string) Scope(Persona user, PageDefinition page)
    {
        var patient = env.ApplicationName is "Medical" or "Clinical" ? user.Patient : "";
        return (user.Partner,patient,page.Key);
    }

    public Workspace Store(Persona user, PageDefinition page) =>
        stores.GetOrAdd(Scope(user,page),
            _ => new Workspace(page.Key,page.Statuses,page.Money,seeds.GetValueOrDefault(page.Key) ?? []));
    public string Cursors(Persona user)
    {
        var contexts = pages.Select(p => (Page:p, Policy:resolver.State(user,p.Key).Menu(user.Role))).Where(c => c.Policy.Enabled && c.Policy.View);
        return JsonSerializer.Serialize(contexts.ToDictionary(c => c.Page.Key,
            c => new { version = c.Policy.Version, cursor = stores.GetValueOrDefault(Scope(user,c.Page))?.Cursor ?? "initial" }));
    }
}

[ApiController, Route("api/{collection}")]
public sealed class ItemsController(Catalog catalog, PageContextResolver resolver, DemoSessions sessions) : ControllerBase
{
    PageContext Current => HttpContext.Context();
    Workspace Store => catalog.Store(HttpContext.Identity(), Current.Page);

    [HttpGet]
    public IActionResult List() => Ok(Store.Snapshot(Current));

    [HttpGet("{id:int}")]
    public IActionResult Get(int id) => Store.Find(id,Current) is { } item ? Ok(item) : NotFound();

    [HttpPost]
    public IActionResult Create(Edit input) => Save(null,input,input.Version,0);
    [HttpPut("{id:int}")]
    public IActionResult Update(int id, Edit input) => Save(id,input,input.Version,input.Revision);
    [HttpDelete("{id:int}")]
    public IActionResult Delete(int id, int version, int revision) => Save(id,null,version,revision);

    IActionResult Save(int? id, Edit? input, int version, int revision)
    {
        var user = HttpContext.Identity();
        var key = Current.Page.Key;
        lock (resolver.State(user,key))
        {
            var context = resolver.Resolve(user,key)!;
            var a = context.Access;
            if (!context.Enabled || !a.View || !(input is null ? a.Delete : id is null ? a.Create : a.Edit))
                return StatusCode(403);
            if (context.Version != version) return Conflict();
            return Store.Write(context,id,input,revision);
        }
    }

    [HttpGet("/events")]
    public async Task Events(CancellationToken token)
    {
        Response.ContentType = "text/event-stream";
        string? last = null;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        var ticks = 0;
        try
        {
            do
            {
                if (!sessions.Active(HttpContext)) break;
                var cursor = catalog.Cursors(HttpContext.Identity());
                if (cursor == last && ++ticks % 15 != 0) continue;
                await Response.WriteAsync(cursor == last ? ": heartbeat\n\n" : $"data: {cursor}\n\n", token);
                await Response.Body.FlushAsync(token);
                last = cursor;
            } while (await timer.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }
}

public static class DemoHost
{
    public static void Run(string[] args, Dictionary<string, string[]> seeds)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddSingleton(PageDefinition.Discover());
        builder.Services.AddSingleton(seeds);
        builder.Services.AddMemoryCache();
        builder.Services.AddSingleton<DemoSessions>();
        builder.Services.AddSingleton<PageContextResolver>();
        builder.Services.AddSingleton<Catalog>();
        builder.Services.AddControllersWithViews(o => o.Filters.Add<ContextFilter>());
        builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
            .WithOrigins("http://localhost:5310")
            .WithMethods("GET", "POST", "PUT", "DELETE").WithHeaders("Content-Type","Authorization")));
        builder.Services.AddResponseCompression();
        var app = builder.Build();
        app.UseRouting();
        app.UseCors();
        app.Use(app.Services.GetRequiredService<DemoSessions>().Authorize);
        app.UseWhen(ctx => ctx.Request.Path.StartsWithSegments("/dist"), branch => branch.UseResponseCompression());
        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl =
                ctx.File.Name.EndsWith(".json") || ctx.File.Name == "harbor-sw.js" ? "no-cache" : "public,max-age=31536000,immutable"
        });
        app.MapControllers();
        app.Run();
    }
}
