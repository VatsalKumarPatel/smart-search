namespace Shared.Ui.Hosting;

/// <summary>
/// "Platform" section of appsettings.json. Every app carries the same section, so each one
/// knows where every other app lives. Nothing here is a path prefix: each app owns a whole
/// (sub)domain and serves from its root.
/// </summary>
public sealed class PlatformOptions
{
    public const string SectionName = "Platform";

    /// <summary>Name of THIS app: "shell" or a key of <see cref="Apps"/>.</summary>
    public string Self { get; set; } = "shell";

    /// <summary>Public origin of the shell (CoreWeb), e.g. https://app.myapp.com. No trailing slash.</summary>
    public string Shell { get; set; } = "http://app.localtest.me:5001";

    /// <summary>Public origin of each module app, keyed by name (clinical, billing, medical, legacy).</summary>
    public Dictionary<string, string> Apps { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
