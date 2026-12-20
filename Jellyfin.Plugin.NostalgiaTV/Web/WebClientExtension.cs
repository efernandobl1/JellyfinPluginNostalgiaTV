using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.NostalgiaTV.Web;

/// <summary>
/// Adds the plugin's script to Jellyfin's web client as it is served. The client has no extension point for
/// the player, and editing its files would need write access and be lost on every update.
/// </summary>
public sealed class WebClientExtension : IStartupFilter
{
    internal static string Script { get; } =
        $"<script defer src=\"../NostalgiaTV/guide.js?v={typeof(WebClientExtension).Assembly.ManifestModule.ModuleVersionId:N}\"></script>";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(AddScript);
        next(app);
    };

    internal static async Task AddScript(HttpContext context, RequestDelegate next)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        if (!HttpMethods.IsGet(context.Request.Method)
            || !(path.EndsWith("/web/", StringComparison.OrdinalIgnoreCase) || path.EndsWith("/web/index.html", StringComparison.OrdinalIgnoreCase)))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        // A plain and complete page is needed: no compression, ranges or "not modified" answers.
        foreach (var header in (string[])["Accept-Encoding", "If-None-Match", "If-Modified-Since", "If-Range", "Range"])
        {
            context.Request.Headers.Remove(header);
        }

        // The page may set its length before it is known that it grows, so headers are fixed at the last moment.
        var original = context.Response.Body;
        using var buffer = new MemoryStream();
        context.Response.Body = buffer;
        try
        {
            await next(context).ConfigureAwait(false);
        }
        finally
        {
            context.Response.Body = original;
        }

        var body = buffer.ToArray();
        if (context.Response.StatusCode == StatusCodes.Status200OK && context.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true)
        {
            var html = Encoding.UTF8.GetString(body);
            var end = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
            if (end >= 0)
            {
                body = Encoding.UTF8.GetBytes(html.Insert(end, Script));
                context.Response.ContentLength = body.Length;
                context.Response.Headers.Remove("ETag");
                context.Response.Headers.Remove("Last-Modified");
                context.Response.Headers.CacheControl = "no-cache";
            }
        }

        if (body.Length > 0)
        {
            await original.WriteAsync(body, context.RequestAborted).ConfigureAwait(false);
        }
    }
}

[ApiController]
[Route("NostalgiaTV/guide.js")]
public sealed class WebClientController : ControllerBase
{
    /// <summary>Public like the rest of the web client; the data it asks for is not.</summary>
    [HttpGet]
    [AllowAnonymous]
    public ActionResult Get()
    {
        Response.Headers.CacheControl = "no-cache";
        return File(typeof(Plugin).Assembly.GetManifestResourceStream("Jellyfin.Plugin.NostalgiaTV.Web.guide.js")!, "text/javascript; charset=utf-8");
    }
}
