using SmartSearch.Application.Dynamic;
using SmartSearch.Host;

var builder = WebApplication.CreateBuilder(args);

var bedrock = builder.Configuration.GetSection("Bedrock").Get<BedrockOptions>() ?? new();
bedrock.ApiKey ??= Environment.GetEnvironmentVariable("AWS_BEARER_TOKEN_BEDROCK");
if (Environment.GetEnvironmentVariable("AWS_REGION") is { Length: > 0 } r && builder.Configuration["Bedrock:Region"] is null) bedrock.Region = r;

builder.Services.AddSingleton(bedrock);
builder.Services.AddHttpClient<IBedrockInvoker, BedrockHttpInvoker>(c => c.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddSingleton(new PlannerOptions { ModelId = bedrock.ModelId, MaxTokens = bedrock.MaxTokens, UsePromptCache = bedrock.UsePromptCache });
builder.Services.AddSingleton<IQueryPlanner, BedrockQueryPlanner>();
builder.Services.AddSingleton(TestCatalog.Build());
builder.Services.AddSingleton(new QueryPlanValidator());
builder.Services.AddSingleton(new SqlCompiler(new SqlCompilerOptions()));

var app = builder.Build();

if (string.IsNullOrWhiteSpace(bedrock.ApiKey))
    app.Logger.LogWarning("No Bedrock API key. Set AWS_BEARER_TOKEN_BEDROCK (or user-secret Bedrock:ApiKey) and restart.");
else
    app.Logger.LogInformation("Bedrock: region {Region}, model {Model}, key ...{Tail}", bedrock.Region, bedrock.ModelId, bedrock.ApiKey[^4..]);

app.MapGet("/health", () => new { ok = true, bedrockKeyConfigured = !string.IsNullOrWhiteSpace(bedrock.ApiKey), bedrock.Region, bedrock.ModelId });

app.MapGet("/", () => Results.Content(Page.Html, "text/html"));

// Question -> Bedrock plan -> validate -> compile SQL. No database needed; shows what would run.
app.MapPost("/api/plan", async (PlanRequest body, IQueryPlanner planner, SemanticCatalog catalog, QueryPlanValidator validator,
    SqlCompiler compiler, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(body.Question)) return Results.BadRequest(new { error = "question is required" });
    if (string.IsNullOrWhiteSpace(bedrock.ApiKey)) return Results.Problem("Bedrock API key is not configured.", statusCode: 503);

    var today = DateTime.Today;
    var entities = SchemaRetriever.Select(body.Question, catalog, 8);
    var system = PlanPrompt.System(entities, catalog, [], today);
    var schema = PlanPrompt.ToolSchema(entities);

    PlannerResult planned;
    try { planned = await planner.PlanAsync(body.Question, system, schema, ct); }
    catch (HttpRequestException ex) { return Results.Problem(ex.Message, statusCode: 502); }

    if (planned.Plan is null) return Results.Ok(new { error = planned.Error, raw = planned.RawPlanJson });

    var check = validator.ValidateSearch(planned.Plan, catalog, _ => true, today);
    var parts = check.Parts.Select(p =>
    {
        if (!p.Result.IsValid) return new { p.Title, valid = false, errors = p.Result.Errors.ToList(), interpretedAs = (string?)null, sql = (string?)null };
        var vp = p.Result.Plan!;
        foreach (var n in vp.NameFilters) n.ResolvedClientIds = [0];   // placeholder: real name matching needs the database
        var q = compiler.Compile(vp, catalog, tenantId: 1, userId: 1, today);
        return new { p.Title, valid = true, errors = new List<string>(), interpretedAs = (string?)PlanDescriber.Describe(vp, catalog, today), sql = (string?)q.Sql };
    });

    return Results.Ok(new
    {
        question = body.Question,
        plan = (object?)(planned.RawPlanJson is null ? null : System.Text.Json.JsonDocument.Parse(planned.RawPlanJson).RootElement),
        globalErrors = check.GlobalErrors,
        parts,
        tokens = new { input = planned.InputTokens, output = planned.OutputTokens }
    });
});

app.Run();

internal sealed record PlanRequest(string? Question);
