var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
builder.Services.AddResponseCompression();
var app = builder.Build();
app.UseWhen(ctx => ctx.Request.Path.StartsWithSegments("/dist"), branch => branch.UseResponseCompression());
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl =
        ctx.File.Name.EndsWith(".json") ? "no-cache" : "public,max-age=31536000,immutable"
});
app.MapControllers();
app.Run();
