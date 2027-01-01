using Microsoft.AspNetCore.Mvc;
using System.Text.Json;
using System.ComponentModel.DataAnnotations;

public record Entry(int Id, string Name, string Detail, string Status, int Revision, DateTimeOffset Updated);
public sealed class Edit
{
    [Required, StringLength(70)] public string Name { get; init; } = "";
    [Required, StringLength(100)] public string Detail { get; init; } = "";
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
        return new Entry(i + 1, fields[0], fields[1], statuses[i % statuses.Length],
            1, DateTimeOffset.UtcNow.AddMinutes(-12 * (i + 1)));
    }).ToDictionary(x => x.Id);
    readonly object gate = new();
    int next = seed.Length;
    int revision = 1;
    public string Epoch { get; } = Guid.NewGuid().ToString("N");
    public string Cursor => $"{Epoch}-{Volatile.Read(ref revision)}";
    public Entry? Find(int id) { lock (gate) return rows.GetValueOrDefault(id); }
    public object Snapshot()
    {
        lock (gate) return new { cursor = Cursor, rows = rows.Values.OrderByDescending(x => x.Updated).ToArray() };
    }

    public IActionResult Write(int? id, Edit? input, int expected)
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
            if (!statuses.Contains(input.Status)) return new BadRequestResult();
            if (money && (!decimal.TryParse(input.Detail, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var amount) || amount <= 0 || decimal.Round(amount, 2) != amount)) return new BadRequestResult();
            var key = id ?? ++next;
            var row = new Entry(key, input.Name.Trim(), input.Detail.Trim(), input.Status,
                ++revision, DateTimeOffset.UtcNow);
            rows[key] = row;
            return id is null ? new CreatedResult($"/api/{collection}/{key}", row) : new OkObjectResult(row);
        }
    }
}

public sealed class Catalog(Dictionary<string, Workspace> stores)
{
    public Workspace? Find(string key) => stores.GetValueOrDefault(key);
    public string Cursors => JsonSerializer.Serialize(stores.ToDictionary(x => x.Key, x => x.Value.Cursor));
}

[ApiController, Route("api/{collection}"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ItemsController(Catalog catalog) : ControllerBase
{
    [HttpGet]
    public IActionResult List(string collection) =>
        catalog.Find(collection) is { } store ? Ok(store.Snapshot()) : NotFound();

    [HttpGet("{id:int}")]
    public IActionResult Get(string collection, int id) =>
        catalog.Find(collection)?.Find(id) is { } item ? Ok(item) : NotFound();

    [HttpPost]
    public IActionResult Create(string collection, Edit input) =>
        catalog.Find(collection)?.Write(null, input, 0) ?? NotFound();

    [HttpPut("{id:int}")]
    public IActionResult Update(string collection, int id, Edit input) =>
        catalog.Find(collection)?.Write(id, input, input.Revision) ?? NotFound();

    [HttpDelete("{id:int}")]
    public IActionResult Delete(string collection, int id, int revision) =>
        catalog.Find(collection)?.Write(id, null, revision) ?? NotFound();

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
                var cursor = catalog.Cursors;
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
        var pages = JsonSerializer.Deserialize<PageDefinition[]>(
            File.ReadAllText(Path.Combine(builder.Environment.ContentRootPath, "pages.json")),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("Missing page definitions");
        var catalog = new Catalog(pages.ToDictionary(page => page.Key,
            page => new Workspace(page.Key, page.Statuses, page.Money, seeds[page.Key])));
        builder.Services.AddSingleton(catalog);
        builder.Services.AddSingleton<IReadOnlyDictionary<string, PageDefinition>>(
            pages.ToDictionary(page => page.Key));
        builder.Services.AddControllersWithViews();
        builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
            .WithOrigins("http://localhost:5310")
            .WithMethods("GET", "POST", "PUT", "DELETE").WithHeaders("Content-Type")));
        builder.Services.AddResponseCompression();
        var app = builder.Build();
        app.UseRouting();
        app.UseCors();
        app.UseWhen(ctx => ctx.Request.Path.StartsWithSegments("/dist"), branch => branch.UseResponseCompression());
        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl =
                ctx.File.Name.EndsWith(".json") ? "no-cache" : "public,max-age=31536000,immutable"
        });
        app.MapControllers();
        app.Run();
    }
}
