using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace WayPoint.App;

/// <summary>
/// Invented vAMSYS pages for the fake source, on a listener of their own on 127.0.0.1. They are not routes of wayPoint's
/// server, so they carry no PIN token. They start with the first use and record every element clicked.
/// </summary>
/// <param name="made">Told the booking's number and time when a booking is submitted.</param>
public sealed class FakeBookingPages(string folder, string mode, Func<DateTimeOffset> now, Action<string, DateTimeOffset> made) : IAsyncDisposable
{
    public static readonly string[] Modes = ["ok", "signed-out", "choose-airline", "booked", "elsewhere", "no-flight", "two-flights",
        "no-aircraft", "two-aircraft", "time-jumps", "no-zone", "no-network", "callsign", "not-ready", "refused", "no-button",
        "changed", "silent", "robot", "signed-out-later", "no-answer",
        // For reading the airline's lists.
        "two-pages", "no-flights", "list-changed", "very-long", "no-from", "no-list-zone", "fleet-booked", "no-times"];

    private const string Center = "/phoenix/flight-center";
    private const string Number = "778899";

    private readonly object _gate = new();
    private WebApplication? _web;
    private Uri? _origin;
    private readonly List<string> _presses = [];
    private int _created, _lists;
    private volatile bool _signedIn, _chosen, _human;
    /// <summary>The invented airline chosen on the choice page; its flights carry it as their operator.</summary>
    private volatile string _airline = "Example Air";
    /// <summary>Ends the answers that are never given, so the listener can go.</summary>
    private readonly CancellationTokenSource _gone = new();

    /// <summary>Null until the first use.</summary>
    public Uri? Origin { get { lock (_gate) return _origin; } }

    /// <summary>The name of every element clicked, in order.</summary>
    public IReadOnlyList<string> Presses { get { lock (_presses) return _presses.ToList(); } }

    private volatile string? _bookedFlight;

    /// <summary>The list's name of the flight booked last: the invented plan for the booking carries it.</summary>
    public string? BookedFlight => _bookedFlight;

    /// <summary>How often a booking was submitted.</summary>
    public int Created => Volatile.Read(ref _created);

    public Uri Start()
    {
        lock (_gate)
        {
            if (_origin is not null) return _origin;
            var builder = WebApplication.CreateSlimBuilder();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0));
            var web = builder.Build();
            web.MapPost("/press", (HttpContext c) =>
            {
                lock (_presses) _presses.Add(c.Request.Query["name"].ToString());
                return Results.NoContent();
            });
            web.MapGet(Center + "/routes", (Delegate)Routes);
            web.MapGet(Center + "/overview", (HttpContext c) => Page(c, "changed.html"));
            web.MapPost("/robot", () =>
            {
                _human = true;
                return Results.Redirect(Center + "/routes");
            });
            web.MapPost("/sign-in", () =>
            {
                _signedIn = true;
                return Results.Redirect(Center + "/routes");
            });
            web.MapPost("/select", async (HttpContext c) =>
            {
                var form = c.Request.HasFormContentType ? await c.Request.ReadFormAsync() : null;
                if (form?["airline"].ToString() is { Length: > 0 } airline) _airline = airline;
                _chosen = true;
                return Results.Redirect(Center + "/routes");
            });
            web.MapGet("/sign-in", (HttpContext c) => Page(c, "sign-in.html", ("{action}", "/sign-in")));
            web.MapGet("/select", (HttpContext c) => Page(c, "choose.html", ("{action}", "/select")));
            // The form asks for a sign-in once: the session ran out on the way.
            web.MapGet(Center + "/dispatch/{id}/{route}", (HttpContext c) =>
                mode == "signed-out-later" && !_signedIn ? Results.Redirect("/sign-in") : Form(c, ""));
            web.MapPost(Center + "/dispatch/{id}/{route}", (HttpContext c) =>
            {
                // Nothing answers: the page stays, and no booking is made.
                if (mode == "silent") return Results.NoContent();
                if (mode == "refused") return Form(c, "<b>Refused</b> by the invented airline");
                Interlocked.Increment(ref _created);
                _bookedFlight = "XAMPLE" + c.Request.RouteValues["route"];
                // The plan is made a little after the booking: 15 s was seen, once.
                made(Number, now().AddSeconds(15));
                return Results.Redirect(Center + "/booking/" + Number);
            });
            web.MapGet(Center + "/booking/{number}", (HttpContext c) => Page(c, "booking.html"));
            web.MapGet("/phoenix/events", (HttpContext c) => Signed() ?? EventsList(c));
            web.MapGet("/phoenix/events/{id}", (HttpContext c, string id) => Signed() ?? EventPage(c, id));
            web.StartAsync().GetAwaiter().GetResult();
            _web = web;
            return _origin = new(web.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single());
        }
    }

    private async Task<IResult> Routes(HttpContext context)
    {
        if (mode == "no-answer")
        {
            using var either = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, _gone.Token);
            try { await Task.Delay(Timeout.Infinite, either.Token); }
            catch (OperationCanceledException) { }
            return Results.StatusCode(503);
        }
        if (mode == "robot" && !_human) return Page(context, "robot.html", ("{action}", "/robot"));
        if (mode == "signed-out" && !_signedIn) return Results.Redirect("/sign-in");
        if (mode == "choose-airline" && !_chosen) return Results.Redirect("/select");
        // A page wayPoint has no name for.
        if (mode == "changed") return Results.Redirect(Center + "/overview");
        var columns = mode != "no-from";
        var here = mode == "elsewhere" ? "XEXC" : "XEXA";
        string Row(string number, string to, string departs = "10:05") =>
            $"    <tr><td>{to} / {to[..1]}{to[2..]}</td><td>XAMPLE{number}</td><td>{WebUtility.HtmlEncode(_airline)}</td><td>XTWN</td><td></td>"
            + $"<td>{departs}</td><td>{(departs.Length > 0 ? "12:05" : "")}</td><td>2:00</td><td>196 NM</td><td>Daily</td><td>Scheduled</td><td></td>"
            + $"<td><a href=\"{Center}/dispatch/12/{number}\">Dispatch</a>"
            // Controls of the real site that wayPoint never presses.
            + (mode == "two-pages" ? "<button type=\"button\">Preview</button><button type=\"button\">Jumpseat</button>" : "")
            + "</td></tr>\n";
        var page = int.TryParse(context.Request.Query["page"], out var p) && p > 0 ? p : 1;
        // Fifty a page: a list of more than wayPoint keeps.
        string Many() => string.Concat(Enumerable.Range((page - 1) * 50, 50)
            .Select(i => Row((1000 + i).ToString(), "XEXD", $"{i / 60 % 24:00}:{i % 60:00}")));
        var pages = mode switch { "two-pages" => 2, "very-long" => 21, _ => 1 };
        var rows = mode switch
        {
            "elsewhere" => Row("101", "XEXB"),
            "no-flight" => Row("101", "XEXD"),
            "two-flights" => Row("101", "XEXB") + Row("103", "XEXB"),
            // One callsign twice, and once without a time: only the time tells them apart.
            "no-times" => Row("101", "XEXB", "") + Row("101", "XEXB") + Row("102", "XEXD", ""),
            "no-flights" => "",
            "very-long" => Many(),
            "two-pages" when page == 2 => Row("103", "XEXC", "14:30"),
            "list-changed" when Interlocked.Increment(ref _lists) > 1 => Row("104", "XEXC", "16:00"),
            _ => Row("101", "XEXB") + Row("102", "XEXD", "11:40"),
        };
        var size = pages > 1 ? "<label>Per page <select><option>25</option><option>50</option></select></label>" : "";
        var next = page < pages ? $"<button type=\"button\" rel=\"next\" hidden>Next</button><a aria-label=\"Next\" href=\"{Center}/routes?page={page + 1}\">›</a>" : "";
        return Page(context, "routes.html", ("{open}", mode == "booked" ? "Additional Booking" : ""), ("{size}", size),
            ("{heading}", here == "XEXA" ? "From Example Field" : "From Example Coast Airport"),
            // The only place with the airport's code.
            ("{menu}", columns ? $"<a href=\"{Center}/routes\">Flights From {here}</a>" : ""),
            // The column says no zone; its folded filter does.
            ("{zone}", mode == "no-list-zone" ? "" : "<div hidden><label>ETD From (UTC) <input type=\"time\"></label></div>"),
            ("{rows}", rows), ("{next}", next));
    }

    /// <summary>The invented airline's events: a focus airport, an event flown on VATSIM only, and a tour on the second page.</summary>
    private sealed record FakeEvent(string Id, string Name, string Type, int Points, string Start, string End, string[] Airports,
        string[] Connected, string Networks, string Description);

    private static readonly FakeEvent[] Events =
    [
        new("41", "Focus on Example Harbour", "Focus Airport", 100, "1st January 26 00:00", "1st February 26 00:00",
            ["Example Harbour Airport | XEXB / XHB"], ["Example Field | XEXA / XEA", "Example Coast Airport | XEXD / XED"], "", "Fly to and from the harbour."),
        new("42", "Invented Horizons", "Event", 2500, "10th January 26 09:00", "10th January 26 15:00",
            ["Example Coast Airport | XEXD / XED"], [], "VATSIM", "An invented evening at the coast."),
        new("43", "Example Coast Tour", "Tour", 500, "5th January 26 00:00", "31st January 26 23:59",
            [], [], "", "Legs: Harbour – XEXC, Coast – XEXD."),
    ];

    /// <summary>The routes' own sign-in and airline choice, for the events pages too.</summary>
    private IResult? Signed() =>
        mode == "signed-out" && !_signedIn ? Results.Redirect("/sign-in")
        : mode == "choose-airline" && !_chosen ? Results.Redirect("/select") : null;

    private static string[] CardLines(FakeEvent e) =>
        [e.Type, $"{e.Start} to {e.End} UTC", $"{e.Points} points", "3 registrations", "Flight time min 50m - 3h", e.Description];

    private IResult EventsList(HttpContext context)
    {
        // Two cards, then the third drawn in place by "Next", as Livewire does.
        var pages = new[] { Events[..2], Events[2..] }.Select(p => p.Select(e => new { id = e.Id, name = e.Name, lines = CardLines(e) })).ToArray();
        var script = $$"""
            var pages = {{System.Text.Json.JsonSerializer.Serialize(pages)}}, at = 0;
            var draw = function () {
              var box = document.getElementById('cards');
              box.textContent = '';
              pages[at].forEach(function (c) {
                var card = document.createElement('article'), title = document.createElement('h2'), link = document.createElement('a');
                link.href = '/phoenix/events/' + c.id;
                link.textContent = c.name;
                title.appendChild(link);
                card.appendChild(title);
                c.lines.forEach(function (l) { var p = document.createElement('p'); p.textContent = l; card.appendChild(p); });
                box.appendChild(card);
              });
              document.getElementById('next').disabled = at >= pages.length - 1;
            };
            document.getElementById('next').addEventListener('click', function () {
              if (at < pages.length - 1) { at++; setTimeout(draw, 300); }
            });
            draw();
            """;
        return Page(context, "events.html", script);
    }

    private IResult EventPage(HttpContext context, string id)
    {
        if (Events.FirstOrDefault(e => e.Id == id) is not { } e) return Results.NotFound();
        static string Items(string[] airports) => string.Concat(airports.Select(a => $"<li>{WebUtility.HtmlEncode(a)}</li>"));
        var first = e.Airports.Length > 0 ? EventIcao(e.Airports[0]) : "";
        return Page(context, "event.html", ("{name}", WebUtility.HtmlEncode(e.Name)), ("{description}", WebUtility.HtmlEncode(e.Description)),
            ("{type}", e.Type), ("{points}", e.Points.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("{start}", e.Start), ("{end}", e.End),
            ("{airports}", Items(e.Airports)), ("{connected}", Items(e.Connected)), ("{first}", first),
            ("{networks}", e.Networks.Length > 0 ? e.Networks : "Any"));
    }

    private static string EventIcao(string line) => line.Split('|')[1].Split('/')[0].Trim();

    private IResult Form(HttpContext context, string alert)
    {
        var aircraft = mode switch
        {
            "no-aircraft" => "['X-OTHR XTWN']",
            "two-aircraft" => "['X-EXMP XTWN', 'X-EXMP XTWN 2']",
            "fleet-booked" => "['X-EXMP | Example twin', 'X-OTHR | Example twin | booked']",
            // More than wayPoint keeps.
            "very-long" => "Array.from({ length: 301 }, function (_, i) { return 'X-' + (1000 + i) + ' XTWN'; })",
            // As the real picker shows them: "registration | type", one booked by another pilot.
            _ => "['X-EXMP | XTWN', 'X-OTHR | XTWN | booked']",
        };
        var script = $$"""
            var fleet = {{aircraft}};
            var id = function (n) { return document.getElementById(n); };
            var picker = id('picker'), list = id('options'), loaded = false;
            // As the real picker: the aircraft come only after a touch, a moment later.
            picker.addEventListener('pointerdown', function () {
              if (loaded) return;
              loaded = true;
              setTimeout(function () {
                fleet.forEach(function (a) {
                  var item = document.createElement('div');
                  item.setAttribute('role', 'option');
                  item.textContent = a;
                  item.addEventListener('click', function () { chosen(a); });
                  list.appendChild(item);
                });
              }, 700);
            });
            picker.addEventListener('click', function () {
              list.hidden = !list.hidden;
              picker.setAttribute('aria-expanded', String(!list.hidden));
            });
            var chosen = function (a) {
              id('picking').remove();
              id('after').appendChild(id('rest').content.cloneNode(true));
              id('chosen').textContent = a;
              id('sum-aircraft').textContent = a.split('|').join('·');
              var sum = function () { id('sum-time').textContent = id('day').value + ' ' + id('time').value; };
              ['day', 'time'].forEach(function (n) { id(n).addEventListener('change', sum); });
              sum();
              if ({{(mode == "time-jumps" ? "true" : "false")}})
                id('time').addEventListener('change', function () { setTimeout(function () { id('time').value = '10:05'; }, 500); });
              id('networks').querySelectorAll('[role=option]').forEach(function (o) {
                o.addEventListener('click', function () { id('network').firstElementChild.textContent = id('sum-network').textContent = o.textContent; });
              });
              document.querySelectorAll('[wire\\:click=submitDispatch]').forEach(function (b) {
                b.addEventListener('click', function () { id('book').submit(); });
              });
            };
            """;
        // The second page's flight goes elsewhere, and its form says so.
        var coast = mode == "two-pages" && context.Request.Path.Value!.EndsWith("/103", StringComparison.Ordinal);
        return Page(context, "form.html", script,
            ("{to}", coast ? "XEXC" : "XEXB"), ("{toName}", coast ? "Example Coast Airport" : "Example Harbour Airport"),
            ("{day}", now().ToUniversalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)),
            ("{alert}", WebUtility.HtmlEncode(alert)),
            ("{callsign}", mode == "callsign" ? "XAMPLE9" : "XAMPLE1"),
            ("{action}", context.Request.Path.Value!),
            ("{timeLabel}", mode == "no-zone" ? "Departure time" : "Departure time (UTC)"),
            ("{networks}", string.Concat((mode == "no-network" ? new[] { "Offline", "Other" } : ["Offline", "VATSIM", "Other"]).Select(n => $"<div role=\"option\">{n}</div>"))),
            ("{ready}", mode == "not-ready" ? "Checking the flight" : "Ready to dispatch"),
            ("{button}", mode == "no-button" ? "Book" : "Create Booking"));
    }

    private IResult Page(HttpContext context, string file, params (string, string)[] values) => Page(context, file, "", values);

    private IResult Page(HttpContext context, string file, string script, params (string Mark, string Value)[] values)
    {
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        // Every click is told, by the script's too.
        var record = """
            document.addEventListener('click', function (e) {
              var el = e.target.closest('button, a, input, select, [role=option], [role=button]') || e.target;
              // What shows of it: a button's hidden words are not its name.
              var name = (el.getAttribute('aria-label') || el.innerText || el.textContent || el.value || el.id || '').trim();
              fetch('/press?name=' + encodeURIComponent(name), { method: 'POST', keepalive: true });
            }, true);
            """;
        var html = File.ReadAllText(Path.Combine(folder, file));
        foreach (var (mark, value) in values) html = html.Replace(mark, value);
        html = html.Replace("{script}", $"<script nonce=\"{nonce}\">{record}\n{script}</script>");
        context.Response.Headers.ContentSecurityPolicy =
            $"default-src 'none'; script-src 'nonce-{nonce}'; connect-src 'self'; style-src 'unsafe-inline'; form-action 'self'; base-uri 'none'";
        context.Response.Headers.CacheControl = "no-store";
        return Results.Content(html, "text/html; charset=utf-8");
    }

    public async ValueTask DisposeAsync()
    {
        WebApplication? web;
        lock (_gate) (web, _web) = (_web, null);
        await _gone.CancelAsync();
        if (web is not null) await web.DisposeAsync();
    }
}
