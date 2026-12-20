using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Shared.Ui.Hosting;

/// <summary>Turns "which app + which path" into the absolute public URL. One place, no string concatenation in views.</summary>
public interface IAppUrls
{
    /// <summary>Public origin of an app ("shell" for the shell), no trailing slash.</summary>
    string Origin(string app);

    /// <summary>Absolute URL of <paramref name="path"/> on <paramref name="app"/>. Path may start with "/" or not.</summary>
    string For(string app, string? path = null);

    /// <summary>Absolute URL on the app that is running this code.</summary>
    string Self(string? path = null);

    /// <summary>
    /// Resolves the two URL notations used in views:
    ///   "~/patients"          -> this app's own origin + /patients
    ///   "app:billing/invoices" -> billing's origin + /invoices   ("app:shell/..." for the shell)
    /// Anything else is returned unchanged.
    /// </summary>
    string Resolve(string value);

    /// <summary>All module origins (not the shell) as JSON, for the shell page's JavaScript.</summary>
    string OriginsJson { get; }

    /// <summary>The shell's origin.</summary>
    string ShellOrigin { get; }
}

internal sealed class AppUrls : IAppUrls
{
    private readonly PlatformOptions _o;

    public AppUrls(IOptions<PlatformOptions> options)
    {
        _o = options.Value;
        ShellOrigin = Trim(_o.Shell);
        OriginsJson = JsonSerializer.Serialize(
            _o.Apps.ToDictionary(kv => kv.Key.ToLowerInvariant(), kv => Trim(kv.Value)));
    }

    public string ShellOrigin { get; }
    public string OriginsJson { get; }

    public string Origin(string app)
    {
        if (string.Equals(app, "shell", StringComparison.OrdinalIgnoreCase)) return ShellOrigin;
        if (_o.Apps.TryGetValue(app, out var origin)) return Trim(origin);
        throw new InvalidOperationException(
            $"Platform:Apps:{app} is not configured. Add its public origin to appsettings.json.");
    }

    public string For(string app, string? path = null) => Origin(app) + Normalize(path);

    public string Self(string? path = null) => For(_o.Self, path);

    public string Resolve(string value)
    {
        if (value.StartsWith("~/", StringComparison.Ordinal))
            return Self(value[1..]);                       // keep the "/" after "~"

        if (value.StartsWith("app:", StringComparison.OrdinalIgnoreCase))
        {
            var rest = value[4..];                         // "billing/invoices?x=1"
            var slash = rest.IndexOf('/');
            var name = slash < 0 ? rest : rest[..slash];
            var path = slash < 0 ? "/" : rest[slash..];
            return For(name, path);
        }
        return value;
    }

    private static string Trim(string origin) => origin.TrimEnd('/');
    private static string Normalize(string? path) =>
        string.IsNullOrEmpty(path) ? "/" : path.StartsWith('/') ? path : "/" + path;
}
