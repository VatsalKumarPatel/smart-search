using Microsoft.AspNetCore.Mvc;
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
public sealed class Workspace(string[] statuses, string[] seed)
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
            if (statuses.Contains("Paid") && (!decimal.TryParse(input.Detail, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var amount) || amount <= 0 || decimal.Round(amount, 2) != amount)) return new BadRequestResult();
            var key = id ?? ++next;
            var row = new Entry(key, input.Name.Trim(), input.Detail.Trim(), input.Status,
                ++revision, DateTimeOffset.UtcNow);
            rows[key] = row;
            return id is null ? new CreatedResult($"/api/items/{key}", row) : new OkObjectResult(row);
        }
    }
}

[ApiController, Route("api/items"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ItemsController(Workspace store) : ControllerBase
{
    [HttpGet] public IActionResult List() => Ok(store.Snapshot());
    [HttpGet("{id:int}")] public IActionResult Get(int id) => store.Find(id) is { } item ? Ok(item) : NotFound();
    [HttpPost] public IActionResult Create(Edit input) => store.Write(null, input, 0);
    [HttpPut("{id:int}")] public IActionResult Update(int id, Edit input) => store.Write(id, input, input.Revision);
    [HttpDelete("{id:int}")] public IActionResult Delete(int id, int revision) => store.Write(id, null, revision);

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
                var cursor = store.Cursor;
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
    public static void Run(string[] args, string[] statuses, params string[] rows)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddSingleton(new Workspace(statuses, rows));
        builder.Services.AddControllers();
        builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
            .WithOrigins("http://localhost:5310")
            .WithMethods("GET", "POST", "PUT", "DELETE").WithHeaders("Content-Type")));
        var app = builder.Build();
        app.UseRouting();
        app.UseCors();
        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl =
                ctx.File.Name.EndsWith(".json") ? "no-cache" : "public,max-age=31536000,immutable"
        });
        app.MapControllers();
        app.Run();
    }
}
