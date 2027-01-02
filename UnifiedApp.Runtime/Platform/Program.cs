var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews();
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .WithOrigins("http://localhost:5311", "http://localhost:5312",
                 "http://localhost:5313", "http://localhost:5314")
    .WithMethods("GET")));
builder.Services.AddResponseCompression();
var app = builder.Build();
app.UseRouting();
app.UseCors();
app.UseWhen(ctx => ctx.Request.Path.StartsWithSegments("/dist"), branch => branch.UseResponseCompression());
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl =
        ctx.File.Name.EndsWith(".json") || ctx.File.Name == "harbor-sw.js" ? "no-cache" : "public,max-age=31536000,immutable"
});
app.MapControllers();
app.Run();
