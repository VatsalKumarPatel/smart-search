using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.Reflection;

// The MVC action is the registration. Attribute routing and the public page key
// come from the same name. No browser or build-time business catalog.
public sealed class WorkspacePageAttribute(string single, string name, string detail, params string[] statuses)
    : HttpGetAttribute("[action]")
{
    public bool RazorOnly { get; set; }
    public bool Primary { get; set; }
    public bool Money { get; set; }
    public PageDefinition Describe(string title) =>
        new(title.ToLowerInvariant(), statuses, Money, title, single, name, detail, Primary, RazorOnly);
}

public record PageDefinition(string Key, string[] Statuses, bool Money,
    string Title, string Single, string Name, string Detail, bool Primary, bool RazorOnly)
{
    public static PageDefinition[] Discover() => typeof(PageDefinition).Assembly.GetTypes()
        .Where(t => t.IsSubclassOf(typeof(WorkspaceController)))
        .SelectMany(t => t.GetMethods())
        .Select(m => m.GetCustomAttribute<WorkspacePageAttribute>()?.Describe(m.Name))
        .OfType<PageDefinition>().OrderByDescending(p => p.Primary).ThenBy(p => p.Title).ToArray();
}

public abstract class WorkspaceController : Controller
{
    protected IActionResult Render() => PartialView(HttpContext.Context().Page);
}

public sealed class ContextFilter(PageContextResolver resolver) : IActionFilter
{
    public void OnActionExecuting(ActionExecutingContext action)
    {
        var http = action.HttpContext;
        var collection = action.RouteData.Values["collection"]?.ToString()
            ?? (action.Controller is WorkspaceController ? action.RouteData.Values["action"]?.ToString()?.ToLowerInvariant() : null);
        if (collection is null) return;
        var context = resolver.Resolve(http.Identity(), collection);
        if (context is null) action.Result = new NotFoundResult();
        else if (!context.Access.View || !context.Enabled) action.Result = new StatusCodeResult(403);
        else if (context.Page.RazorOnly && action.Controller is ItemsController) action.Result = new NotFoundResult();
        else http.Items[typeof(PageContext)] = context;
    }
    public void OnActionExecuted(ActionExecutedContext action) { }
}

public static class RequestContext
{
    public static Persona Identity(this HttpContext http) => (Persona)http.Items[typeof(Persona)]!;
    public static PageContext Context(this HttpContext http) => (PageContext)http.Items[typeof(PageContext)]!;
}
