using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace WayPoint.App;

/// <summary>
/// An invented planning page for the fake source, on a listener of its own on 127.0.0.1. It is not a route of wayPoint's
/// server, so it carries no PIN token. It starts with the first use.
/// </summary>
/// <param name="made">Told the plan id when the form is submitted.</param>
public sealed class FakePlanPage(string folder, string mode, Action<string> made) : IAsyncDisposable
{
    public static readonly string[] Modes = ["ok", "signed-out", "differs", "missing", "no-button", "changed", "slow", "silent", "robot", "signed-out-later", "no-answer"];

    private readonly object _gate = new();
    private WebApplication? _web;
    private Uri? _origin;
    private int _generated;
    private volatile bool _signedIn, _human;
    /// <summary>Ends the answers that are never given, so the listener can go.</summary>
    private readonly CancellationTokenSource _gone = new();

    /// <summary>Null until the first use.</summary>
    public Uri? Origin { get { lock (_gate) return _origin; } }

    /// <summary>How often the form was submitted.</summary>
    public int Generated => Volatile.Read(ref _generated);

    public Uri Start()
    {
        lock (_gate)
        {
            if (_origin is not null) return _origin;
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0));
            var web = builder.Build();
            web.MapGet("/options/custom", async (HttpContext c) =>
            {
                if (mode != "no-answer") return Options(c);
                using var either = CancellationTokenSource.CreateLinkedTokenSource(c.RequestAborted, _gone.Token);
                try { await Task.Delay(Timeout.Infinite, either.Token); }
                catch (OperationCanceledException) { }
                return Results.StatusCode(503);
            });
            web.MapPost("/robot", (HttpContext c) =>
            {
                _human = true;
                return Results.Redirect(Next(c));
            });
            web.MapGet("/sign-in", (HttpContext c) => Page(c, Read("sign-in.html").Replace("{next}", Encode(c.Request.Query["next"].ToString()))));
            web.MapPost("/sign-in", (HttpContext c) =>
            {
                _signedIn = true;
                return Results.Redirect(Next(c));
            });
            web.MapGet("/briefing/latest", (HttpContext c) => Page(c, Read("briefing.html")));
            web.MapPost("/briefing/latest", (HttpContext c) =>
            {
                // Nothing answers: the page stays, and no plan is made.
                if (mode == "silent") return Results.NoContent();
                Interlocked.Increment(ref _generated);
                made(c.Request.Query["static_id"].ToString());
                return Page(c, Read("briefing.html"));
            });
            web.StartAsync().GetAwaiter().GetResult();
            _web = web;
            return _origin = new(web.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single());
        }
    }

    private static string Next(HttpContext context)
    {
        var next = context.Request.Query["next"].ToString();
        return next.StartsWith("/options/custom", StringComparison.Ordinal) ? next : "/options/custom";
    }

    private IResult Options(HttpContext context)
    {
        if (mode == "signed-out" && !_signedIn)
            return Results.Redirect("/sign-in?next=" + Uri.EscapeDataString(context.Request.Path + context.Request.QueryString));
        if (mode == "changed") return Page(context, Read("changed.html"));
        var here = Uri.EscapeDataString(context.Request.Path + context.Request.QueryString);
        if (mode == "robot" && !_human)
            return Page(context, Read("robot.html").Replace("{action}", "/robot?next=" + here).Replace("{script}", ""));
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var fields = new StringBuilder();
        foreach (var (name, values) in context.Request.Query)
        {
            if (mode == "missing" && name == "dest") continue;
            // The real page shows the hour and the minute in one field with the day.
            if (name is "deph" or "depm") continue;
            var value = mode == "differs" && name == "dest" ? "ZZZZ" : values.ToString();
            var shown = mode == "slow" ? $"value=\"\" data-value=\"{Encode(value)}\"" : $"value=\"{Encode(value)}\"";
            fields.Append($"<label>{Encode(name)} <input name=\"{Encode(name)}\" {shown}></label>\n");
        }
        if (context.Request.Query["deph"].ToString() is { Length: > 0 } hour)
            fields.Append($"<label>date <input name=\"date\" value=\"{Encode($"10 Jan 2026 - {hour}:{context.Request.Query["depm"]}")}\"></label>\n");
        var generate = $"<script nonce=\"{nonce}\">document.getElementById('options-generate').addEventListener('click', function () {{ document.getElementById('plan').submit(); }});</script>";
        var script = generate + (mode == "slow"
            ? $"<script nonce=\"{nonce}\">setTimeout(function () {{ document.querySelectorAll('[data-value]').forEach(function (i) {{ i.value = i.dataset.value; }}); }}, 5000);</script>"
            // Signed out before the press has settled.
            : mode == "signed-out-later" && !_signedIn
                ? $"<script nonce=\"{nonce}\">setTimeout(function () {{ location.href = '/sign-in?next={here}'; }}, 1000);</script>"
                : "");
        return Page(context, Read("options.html")
            .Replace("{action}", "/briefing/latest?static_id=" + Uri.EscapeDataString(context.Request.Query["static_id"].ToString()))
            .Replace("{fields}", fields.ToString())
            .Replace("{button}", mode == "no-button" ? "Make the plan" : "Generate Flight")
            .Replace("{script}", script), nonce);
    }

    private static IResult Page(HttpContext context, string html, string? nonce = null)
    {
        context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; form-action 'self'; base-uri 'none'"
            + (nonce is null ? "" : $"; script-src 'nonce-{nonce}'");
        context.Response.Headers.CacheControl = "no-store";
        return Results.Content(html, "text/html; charset=utf-8");
    }

    private string Read(string file) => File.ReadAllText(Path.Combine(folder, file));

    private static string Encode(string text) => WebUtility.HtmlEncode(text);

    public async ValueTask DisposeAsync()
    {
        WebApplication? web;
        lock (_gate) (web, _web) = (_web, null);
        await _gone.CancelAsync();
        if (web is not null) await web.DisposeAsync();
    }
}
