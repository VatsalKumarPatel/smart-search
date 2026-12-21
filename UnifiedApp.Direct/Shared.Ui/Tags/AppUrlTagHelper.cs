using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Shared.Ui.Hosting;

namespace Shared.Ui.Tags;

/// <summary>
/// Makes module URLs absolute, so a fragment that lands in the SHELL's page still calls the
/// module that rendered it (the browser would otherwise resolve "/createpatient" against the
/// shell's origin).
///
/// In a view write:
///     hx-post="~/createpatient"          -> http://clinical.../createpatient   (this app)
///     hx-get="app:billing/invoices"      -> http://billing.../invoices         (another app)
///     hx-get="app:shell/embed?src=/x"    -> http://app.../embed?src=/x         (the shell)
///     data-page-script="~/js/pages/a.js" -> absolute module URL for import()
/// Works for hx-get/post/put/patch/delete and data-page-script. Anything else is left alone,
/// so plain relative URLs keep working for shell-only screens.
/// </summary>
[HtmlTargetElement("*", Attributes = "hx-get")]
[HtmlTargetElement("*", Attributes = "hx-post")]
[HtmlTargetElement("*", Attributes = "hx-put")]
[HtmlTargetElement("*", Attributes = "hx-patch")]
[HtmlTargetElement("*", Attributes = "hx-delete")]
[HtmlTargetElement("*", Attributes = "data-page-script")]
public sealed class AppUrlTagHelper : TagHelper
{
    private static readonly string[] AttributeNames =
        { "hx-get", "hx-post", "hx-put", "hx-patch", "hx-delete", "data-page-script" };

    private readonly IAppUrls _urls;
    public AppUrlTagHelper(IAppUrls urls) => _urls = urls;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        foreach (var name in AttributeNames)
        {
            if (!output.Attributes.TryGetAttribute(name, out var attr)) continue;

            string raw;
            var isHtml = false;
            switch (attr.Value)
            {
                case string s:
                    raw = s;
                    break;
                case IHtmlContent html:        // value mixes text and @expressions (e.g. "~/edit/@Model.Id")
                    using (var sw = new StringWriter())
                    {
                        html.WriteTo(sw, HtmlEncoder.Default);
                        raw = sw.ToString();   // already HTML-encoded
                    }
                    isHtml = true;
                    break;
                default:
                    continue;
            }

            var resolved = _urls.Resolve(raw);
            if (resolved == raw) continue;

            // HTML content stays "already encoded"; a plain string is encoded by the writer.
            object value = isHtml ? new HtmlString(resolved) : resolved;
            output.Attributes.SetAttribute(name, value);
        }
    }
}
