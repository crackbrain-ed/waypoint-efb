using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WayPoint.Core.Network;

namespace WayPoint.App;

/// <summary>
/// The filing page of a network with the names, labels and units of the real one (seen 19 Dec 2026), for the fake source, on a listener of its own on 127.0.0.1. It is not a route of
/// wayPoint's server, so it carries no PIN token. It starts with the first use and records every button pressed.
/// </summary>
public sealed class FakeFilingPage(string folder, string mode, Func<DateTimeOffset> now) : IAsyncDisposable
{
    private static readonly (string Field, string Name, string Label, string Other)[] Form =
    [
        ("callsign", "callsign", "* Callsign", "XOTHER9"), ("type", "aircraft", "* Aircraft Type (ICAO)", "XONE"),
        ("departure", "departure", "* Departure", "XEXD"), ("destination", "arrival", "* Arrival", "XEXD"),
        ("alternate", "alternate", "Alternate", "XEXD"), ("level", "altitude", "* Altitude (ft)", "35000"),
        ("offBlock", "off_block_time", "* Off Block UTC (HHMM)", "2359"),
        // The real route field has no label.
        ("route", "route", "", "XAAAF"),
        // The further fields, filled from the link as the real page fills them.
        ("equipment", "equipment", "* Equipment (ICAO/FAA)", "Y"), ("transponder", "transponder", "Transponder (Skip if FAA Equip)", "C"),
        ("speed", "speed", "* Airspeed (knots)", "100"), ("eet", "enroute_time", "* Enroute Time (HHMM)", "2359"),
        ("endurance", "fuel_time", "* Fuel Endurance (HHMM)", "0001"),
    ];

    public static readonly string[] Modes =
    [
        "ok", "signed-out", "signed-in-twice", "by-hand-419", "by-hand-500", .. Form.Select(f => "differs-" + f.Field.ToLowerInvariant()),
        "missing", "no-button", "disabled", "twice", "changed", "error", "silent",
    ];

    private readonly object _gate = new();
    private readonly List<string> _presses = [];
    private WebApplication? _web;
    private Uri? _origin;
    private DateTimeOffset? _pressedAt;
    private volatile bool _signedIn;
    private int _signIns;
    private readonly TaskCompletionSource _firstSent = new(TaskCreationOptions.RunContinuationsAsynchronously), _secondSent = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly TaskCompletionSource _sendByHand = new(TaskCreationOptions.RunContinuationsAsynchronously), _formAgain = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>In the modes "by-hand": the form with no usable button is sent as the pilot would, and the answer is an error.</summary>
    public void SendByHand() => _sendByHand.TrySetResult();

    /// <summary>The form, now with its button, stands again after that error.</summary>
    public Task FormAgain => _formAgain.Task;

    private bool ByHand => mode.StartsWith("by-hand-", StringComparison.Ordinal);

    public int SignIns => Volatile.Read(ref _signIns);

    /// <summary>Null until the first use.</summary>
    public Uri? Origin { get { lock (_gate) return _origin; } }

    /// <summary>Every button pressed, by its value.</summary>
    public IReadOnlyList<string> Presses { get { lock (_gate) return _presses.ToList(); } }

    private readonly TaskCompletionSource<string> _nextPress = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes with the first button pressed: tests await it rather than poll or sleep.</summary>
    public Task<string> NextPress => _nextPress.Task;

    private readonly TaskCompletionSource _served = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes when the filing page is first asked for: the page has begun to load.</summary>
    public Task Served => _served.Task;

    /// <summary>When File Plan was pressed last.</summary>
    public DateTimeOffset? PressedAt { get { lock (_gate) return _pressedAt; } }

    public Uri Start()
    {
        lock (_gate)
        {
            if (_origin is not null) return _origin;
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0));
            var web = builder.Build();
            web.MapGet("/pilots/flightplan", (HttpContext c) =>
            {
                _served.TrySetResult();
                return mode is "signed-out" or "signed-in-twice" && !_signedIn
                    ? Results.Redirect("/sign-in?next=" + Uri.EscapeDataString(c.Request.Path + c.Request.QueryString))
                    : Html(Page(c.Request.QueryString.Value ?? ""));
            });
            web.MapGet("/sign-in", (HttpContext c) =>
                Html(Read("sign-in.html").Replace("{next}", Uri.EscapeDataString(c.Request.Query["next"].ToString()))
                    + (mode == "signed-in-twice" ? "<script>var form = document.querySelector('form'); form.submit(); fetch('/sign-in/first').then(function () { form.submit(); });</script>" : "")));
            web.MapGet("/by-hand", () => _sendByHand.Task);
            web.MapGet("/form-again", () => _formAgain.TrySetResult());
            web.MapGet("/sign-in/first", () => _firstSent.Task);
            web.MapPost("/sign-in", async (HttpContext c) =>
            {
                var sent = Interlocked.Increment(ref _signIns);
                _signedIn = true;
                if (mode == "signed-in-twice")
                {
                    // The first is good, and its answer comes too late: the second one's has taken its place.
                    (sent == 1 ? _firstSent : _secondSent).TrySetResult();
                    if (sent > 1) return Results.Content("<!doctype html><title>Page Expired</title><p>419</p>", "text/html", statusCode: 419);
                    await _secondSent.Task;
                }
                var next = c.Request.Query["next"].ToString();
                return Results.Redirect(next.StartsWith("/pilots/", StringComparison.Ordinal) ? next : "/pilots/flightplan");
            });
            web.MapPost("/press", async (HttpContext c) =>
            {
                var pressed = (await c.Request.ReadFormAsync())["do"].ToString();
                lock (_gate)
                {
                    _presses.Add(pressed);
                    if (pressed == "file" && mode != "silent") _pressedAt = now();
                }
                _nextPress.TrySetResult(pressed);
                if (ByHand && pressed == "pilot") return Results.Content("<!doctype html><title>Error</title>", "text/html", statusCode: int.Parse(mode[^3..]));
                return mode == "silent" ? Results.NoContent() : Html(Read("filed.html"));
            });
            web.StartAsync().GetAwaiter().GetResult();
            _web = web;
            return _origin = new(web.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single());
        }
    }

    private string Page(string query)
    {
        var text = FilingText.Parse(new Uri($"http://localhost/pilots/flightplan{query}"), "raw", "fuel_time");
        var fields = new StringBuilder();
        foreach (var (field, own, label, other) in Form)
        {
            if (mode == "missing" && field == "route") continue;
            var value = text is null ? "" : field switch
            {
                "callsign" => text.Callsign, "type" => text.Type, "departure" => text.Departure, "destination" => text.Destination,
                "alternate" => text.Alternate ?? "", "level" => Number(text.Level) is { } hundreds ? $"{hundreds * 100}" : "", "offBlock" => text.OffBlock, "route" => text.Route,
                "equipment" => text.Equipment, "transponder" => text.Transponder, "speed" => $"{Number(text.Speed)}",
                "eet" => text.Eet, _ => text.Endurance ?? "",
            };
            if (mode == "differs-" + field.ToLowerInvariant()) value = other;
            var (name, words) = mode == "changed" ? ("other_" + own, "Something else " + field) : (own, label);
            if (words.Length > 0) fields.Append($"<p><label for=\"{name}\">{words}</label> ");
            else fields.Append("<p>");
            fields.Append($"<input id=\"{name}\" name=\"{name}\" value=\"{WebUtility.HtmlEncode(value)}\"></p>\n");
        }
        var unsent = ByHand && Presses.Count == 0;
        const string File = "<button type=\"submit\" name=\"do\" value=\"file\">File Plan (FPL)</button>";
        var buttons = mode switch
        {
            "no-button" or "changed" => "",
            "disabled" => File.Replace("<button ", "<button disabled "),
            "twice" => File + "\n" + File,
            _ when unsent => File.Replace("<button ", "<button disabled ") + "<input type=\"hidden\" name=\"do\" value=\"pilot\">"
                + "<script>fetch('/by-hand').then(function () { document.querySelector('form').submit(); });</script>",
            _ when ByHand => File + "<script>addEventListener('load', function () { fetch('/form-again'); });</script>",
            _ => File,
        };
        return Read("form.html")
            .Replace("{error}", mode == "error" ? "<div role=\"alert\">Invented error.</div>" : "")
            .Replace("{fields}", fields.ToString()).Replace("{buttons}", buttons);
    }

    /// <summary>The number in F250 or N0420.</summary>
    private static int? Number(string text) => text.Length > 1 && int.TryParse(text[1..], out var n) ? n : null;

    private static IResult Html(string html) => Results.Content(html, "text/html; charset=utf-8");

    private string Read(string name) => File.ReadAllText(Path.Combine(folder, name));

    public async ValueTask DisposeAsync()
    {
        WebApplication? web;
        lock (_gate) (web, _web) = (_web, null);
        if (web is not null) await web.DisposeAsync();
    }
}
