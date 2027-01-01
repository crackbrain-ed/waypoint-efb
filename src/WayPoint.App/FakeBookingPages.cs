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
/// The invented airline's pages for the fake source, on a listener of their own on 127.0.0.1. They are not routes of wayPoint's
/// server, so they carry no PIN token. They start with the first use and record every element clicked.
/// </summary>
/// <param name="made">Told the booking's number and time when a booking is submitted.</param>
/// <param name="faster">How many times faster the pages' own timers run, for a test whose window runs as much faster.</param>
public sealed class FakeBookingPages(string folder, string mode, Func<DateTimeOffset> now, Action<string, DateTimeOffset> made, double faster = 1) : IAsyncDisposable
{
    public static readonly string[] Modes = ["ok", "signed-out", "choose-airline", "booked", "elsewhere", "no-flight", "two-flights",
        "no-aircraft", "two-aircraft", "time-jumps", "no-zone", "no-network", "callsign", "other-airline", "not-ready", "refused", "no-button",
        "changed", "silent", "robot", "signed-out-later", "no-answer",
        // For reading the airline's lists.
        "two-pages", "no-flights", "list-changed", "very-long", "no-from", "no-list-zone", "fleet-booked", "no-times",
        // A booking is open: the menu in its real shape, folded away.
        "open-booking",
        "no-booking",
        // For the jumpseat, which "elsewhere" offers as the real page does.
        "jumpseat-none", "jumpseat-two", "jumpseat-slow", "jumpseat-loading", "jumpseat-charge", "jumpseat-field", "jumpseat-submits", "jumpseat-booked",
        "jumpseat-no-button", "jumpseat-there", "jumpseat-silent", "jumpseat-refused", "jumpseat-lost", "jumpseat-no-from", "jumpseat-airline",
        // The pilot's airlines on the choice page, as seen on 20 December 2026.
        "airlines", "one-airline", "airlines-unreadable", "airlines-open-booking", "airline-changed", "airlines-silent",
        // The pick lands on the page that says the airline was changed, as it may in a window that was open at another airline.
        "airlines-changed-after-pick"];

    /// <summary>The invented airlines of the choice page: id, name, code and the pilot's username there.</summary>
    private static readonly (string Id, string Name, string Prefix, string Pilot)[] Airlines =
        [("901", "Example Air", "XEXA", "EXA0000"), ("902", "Sample Air", "XEXB", "EXB0001")];

    /// <summary>The choice page shows the pilot's airlines as cards.</summary>
    private bool Cards => mode is "airlines" or "one-airline" or "airlines-unreadable" or "airlines-open-booking" or "airline-changed" or "airlines-silent" or "airlines-changed-after-pick";

    private bool OpenBooking => mode is "open-booking" or "airlines-open-booking";
    private int _changed, _back;

    private const string Center = "/phoenix/flight-center";
    private const string Number = "778899";

    private readonly object _gate = new();
    private WebApplication? _web;
    private Uri? _origin;
    private readonly List<string> _presses = [], _downs = [];
    private int _created, _lists, _jumpseats;
    /// <summary>Where a jumpseat took the pilot.</summary>
    private volatile string? _landed;
    private volatile bool _signedIn, _chosen, _human;
    /// <summary>The invented airline chosen on the choice page; its flights carry it as their operator.</summary>
    private volatile string _airline = "Example Air";
    /// <summary>The pilot's username in the header: another one at each airline.</summary>
    private string Pilot => mode is "jumpseat-airline" or "other-airline" && Volatile.Read(ref _lists) > 1 || _airline != "Example Air" ? "EXB0001" : "EXA0000";
    /// <summary>Ends the answers that are never given, so the listener can go.</summary>
    private readonly CancellationTokenSource _gone = new();

    /// <summary>Null until the first use.</summary>
    public Uri? Origin { get { lock (_gate) return _origin; } }

    /// <summary>The name of every element clicked, in order.</summary>
    public IReadOnlyList<string> Presses { get { lock (_presses) return _presses.ToList(); } }

    /// <summary>The name of every element the mouse went down on, in order.</summary>
    public IReadOnlyList<string> Downs { get { lock (_presses) return _downs.ToList(); } }

    private volatile string? _bookedFlight;

    /// <summary>The list's name of the flight booked last: the invented plan for the booking carries it.</summary>
    public string? BookedFlight => _bookedFlight;

    /// <summary>How often a booking was submitted.</summary>
    public int Created => Volatile.Read(ref _created);

    /// <summary>How often "Take me back to Phoenix" on the changed page was pressed.</summary>
    public int TakeMeBack => Volatile.Read(ref _back);

    /// <summary>How often a jumpseat was submitted.</summary>
    public int Jumpseats => Volatile.Read(ref _jumpseats);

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
                lock (_presses) (c.Request.Query["on"] == "mousedown" ? _downs : _presses).Add(c.Request.Query["name"].ToString());
                return Results.NoContent();
            });
            web.MapGet(Center + "/routes", (Delegate)Routes);
            web.MapGet(Center + "/overview", (HttpContext c) => Page(c, "changed.html"));
            web.MapPost("/jumpseat", (HttpContext c) =>
            {
                Interlocked.Increment(ref _jumpseats);
                if (mode is not ("jumpseat-silent" or "jumpseat-refused" or "jumpseat-lost")) _landed = c.Request.Query["to"].ToString();
                return Results.NoContent();
            });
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
                // A card's pick says the airline's id, as the real page's Livewire call does.
                if (Airlines.FirstOrDefault(a => a.Id == c.Request.Query["airline"].ToString()) is { Name: { } picked })
                {
                    (_airline, _chosen) = (picked, true);
                    return Results.NoContent();
                }
                var form = c.Request.HasFormContentType ? await c.Request.ReadFormAsync() : null;
                if (form?["airline"].ToString() is { Length: > 0 } airline) _airline = airline;
                _chosen = true;
                return Results.Redirect(Center + "/routes");
            });
            web.MapGet("/sign-in", (HttpContext c) => Page(c, "sign-in.html", ("{action}", "/sign-in")));
            web.MapGet("/select", (HttpContext c) => Cards ? Choice(c) : Page(c, "choose.html", ("{action}", "/select")));
            web.MapGet("/phoenix", (HttpContext c) => Page(c, "phoenix.html"));
            web.MapGet("/phoenix/airline-changed", (HttpContext c) => Page(c, "airline-changed.html", """
                document.getElementById('take-me-back').addEventListener('click', function () {
                  fetch('/take-me-back', { method: 'POST', keepalive: true }).then(function () { location.href = '/phoenix'; });
                });
                """));
            // Its one button: told apart from every other press.
            web.MapPost("/take-me-back", () =>
            {
                Interlocked.Increment(ref _back);
                return Results.NoContent();
            });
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
            web.MapGet(Center + "/booking", (HttpContext c) => Page(c, "booking-open.html"));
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
        if (mode == "no-booking") return Page(context, "no-booking.html");
        // A page wayPoint has no name for.
        if (mode == "changed") return Results.Redirect(Center + "/overview");
        // The airline was switched in another window: once, the page that says so stands in the way.
        if (mode == "airline-changed" && Interlocked.Increment(ref _changed) == 1) return Results.Redirect("/phoenix/airline-changed");
        var away = mode == "elsewhere" || mode.StartsWith("jumpseat", StringComparison.Ordinal);
        // Nothing on the page says the airport once the jumpseat is made.
        var columns = mode is not "no-from" && !OpenBooking && !(mode == "jumpseat-no-from" && _landed is not null);
        if (mode is "jumpseat-airline" or "other-airline") Interlocked.Increment(ref _lists);
        // "there": the pilot was moved since the list was read first.
        var here = _landed ?? (!away || (mode == "jumpseat-there" && Interlocked.Increment(ref _lists) > 1) ? "XEXA" : "XEXC");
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
            _ when !columns && away => "",
            _ when here == "XEXC" => Row("101", "XEXB"),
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
        return Page(context, "routes.html", away ? JumpseatScript : "", ("{open}", mode == "booked" ? "Additional Booking" : ""), ("{size}", size),
            ("{heading}", OpenBooking ? "<span>From Example Coast Airport</span> <span>UTC</span>" : !columns && away ? "" : here == "XEXA" ? "From Example Field" : "From Example Coast Airport"),
            // The only place with the airport's code.
            ("{menu}", (columns ? $"<a id=\"from\" href=\"{Center}/routes\">Flights From {here}</a>" : "")
                + (OpenBooking ? $"<div hidden><a href=\"{Center}/booking\"><i></i><span>View Booking</span></a><a href=\"{Center}/routes\"><i></i><span>Additional Booking</span></a></div>" : "")
                + (mode == "jumpseat-booked" ? $"<a href=\"{Center}/booking\">View Booking</a>" : "")),
            ("{jump}", mode is "jumpseat-booked" or "jumpseat-no-button" ? "" : "<button type=\"button\" id=\"jump\">Jumpseat</button>"),
            ("{box}", away ? File.ReadAllText(Path.Combine(folder, "jumpseat.html")).Replace("{here}", here)
                .Replace("{more}", mode switch
                {
                    "jumpseat-charge" => "<p>This costs 500 invented points.</p>",
                    "jumpseat-field" => "<label>Reason <input type=\"text\"></label>",
                    _ => "",
                }) : ""),
            // The column says no zone; its folded filter does.
            ("{zone}", mode == "no-list-zone" ? "" : "<div hidden><label>ETD From (UTC) <input type=\"time\"></label></div>"),
            ("{rows}", rows), ("{next}", next));
    }

    /// <summary>
    /// As the real box, seen on 27 December 2026: the airports come a moment after a touch, the first 50 of them alone. The others come
    /// by the search, which hears nothing before its field had a focus event, and what is typed while the airports load is lost. It finds
    /// loosely, so a code nobody has lists others. An airport is taken as the mouse goes down on it, not by a click, and the list is drawn anew.
    /// </summary>
    private string JumpseatScript => $$"""
        var mode = '{{mode}}';
        var id = function (n) { return document.getElementById(n); };
        var places = [];
        for (var n = 1; n <= 55; n++) places.push('XA' + (n < 10 ? '0' : '') + n + ' / XA' + n + ' - Example Strip');
        places.push('XEXD / XEXA - Example Coast Airport', 'XEXA / XEA - Example Field', 'XEXB / XHB - Example Harbour Airport', 'XEXE / XEE - Example Isle');
        if (mode === 'jumpseat-none') places.splice(56, 1);
        if (mode === 'jumpseat-two') places.push('XEXA / XEZ - Example Field Water Aerodrome');
        var show = function (found) {
          id('places').textContent = '';
          found.forEach(function (a) {
            var item = document.createElement('div');
            item.setAttribute('role', 'option');
            item.textContent = a;
            item.addEventListener('mousedown', function () {
              id('place').firstElementChild.textContent = a;
              // The picker then holds a button of its own beside the airport.
              while (id('place').children[1]) id('place').children[1].remove();
              var remove = document.createElement('button');
              remove.type = 'button';
              remove.textContent = 'Remove item';
              id('place').appendChild(remove);
              id('down').hidden = true;
              id('place').setAttribute('aria-expanded', 'false');
              if (mode === 'jumpseat-submits') id('send').after(id('send').cloneNode(true));
              show(places.slice(0, 50));
            });
            id('places').appendChild(item);
          });
        };
        if (id('jump')) id('jump').addEventListener('click', function () { setTimeout(function () { id('box').hidden = false; }, 300); });
        // An option of the list itself, as on the real page.
        var loading = false, loads = function (found, after) {
          show(['Loading...']);
          loading = true;
          setTimeout(function () { loading = false; show(found); }, after);
        };
        var loaded = false;
        id('place').addEventListener('pointerdown', function () {
          if (!loaded) loads(places.slice(0, 50), mode === 'jumpseat-loading' ? 6000 : 500);
          loaded = true;
        });
        id('place').addEventListener('click', function () {
          id('down').hidden = !id('down').hidden;
          id('place').setAttribute('aria-expanded', String(!id('down').hidden));
        });
        var focused = false;
        id('find').addEventListener('focus', function () { focused = true; });
        id('find').addEventListener('blur', function () { focused = false; });
        id('find').addEventListener('input', function () {
          if (!focused || loading) return;
          var text = id('find').value.toLowerCase();
          var found = places.filter(function (a) { return a.toLowerCase().indexOf(text) >= 0; });
          if (mode === 'jumpseat-slow') return setTimeout(function () { show(found); }, 5000);
          loads(found.length ? found : places.slice(0, 2), 700);
        });
        id('cancel').addEventListener('click', function () { id('box').hidden = true; });
        id('send').addEventListener('click', function () {
          var a = id('place').firstElementChild.textContent, to = a.split(' ')[0];
          fetch('/jumpseat?to=' + to, { method: 'POST' }).then(function () {
            if (mode === 'jumpseat-silent') return;
            if (mode === 'jumpseat-refused') {
              id('told').innerHTML = '<div class="fi-no-notification fi-color-danger"></div>';
              id('told').firstElementChild.textContent = 'You can <b>not</b> jumpseat to ' + to + ' now.';
              return;
            }
            setTimeout(function () {
              id('box').hidden = true;
              if (mode === 'jumpseat-lost') return;
              id('told').textContent = 'Successfully jumpseated to ' + to + ' - ' + a.split(' - ')[1];
              id('from').textContent = 'Flights From ' + to;
            }, 700);
          });
        });
        """;

    /// <summary>The invented airline's events: a focus airport, an event flown on one network only, and a tour on the second page.</summary>
    private sealed record FakeEvent(string Id, string Name, string Type, int Points, string Start, string End, string[] Airports,
        string[] Connected, string Networks, string Description);

    private static readonly FakeEvent[] Events =
    [
        new("41", "Focus on Example Harbour", "Focus Airport", 100, "1st January 26 00:00", "1st February 26 00:00",
            ["Example Harbour Airport | XEXB / XHB"], ["Example Field | XEXA / XEA", "Example Coast Airport | XEXD / XED"], "", "Fly to and from the harbour."),
        new("42", "Invented Horizons", "Event", 2500, "10th January 26 09:00", "10th January 26 15:00",
            ["Example Coast Airport | XEXD / XED"], [], WayPoint.Plugins.ProgramNames.ExampleNetwork, "An invented evening at the coast."),
        new("43", "Example Coast Tour", "Tour", 500, "5th January 26 00:00", "31st January 26 23:59",
            [], [], "", "Legs: Harbour – XEXC, Coast – XEXD."),
    ];

    /// <summary>The routes' own sign-in and airline choice, for the events pages too.</summary>
    private IResult? Signed() =>
        mode == "signed-out" && !_signedIn ? Results.Redirect("/sign-in")
        : mode == "choose-airline" && !_chosen ? Results.Redirect("/select") : null;

    /// <summary>
    /// The choice page as the real one: a card per airline with its values in attributes, its pick button, its star and a wide
    /// row that picks too; then partnerships with Register links. A pick tells the airline's id and goes to the dashboard.
    /// </summary>
    private IResult Choice(HttpContext context)
    {
        var shown = mode == "one-airline" ? Airlines[..1] : Airlines;
        string Card((string Id, string Name, string Prefix, string Pilot) a, bool starred)
        {
            var name = mode == "airlines-unreadable" && a.Id == "902" ? "" : $" data-airline-name=\"{WebUtility.HtmlEncode(a.Name)}\"";
            return $"""
                  <div class="card" data-airline-id="{a.Id}"{name} data-airline-prefix="{a.Prefix}" data-pilot-username="{a.Pilot}">
                    <p>Invented motto of {WebUtility.HtmlEncode(a.Name)}</p>
                    <div class="row">
                      <button type="button" wire:click="login({a.Id}, 'phoenix')">{a.Pilot}</button>
                      <button type="button" data-star-action="toggle" data-pilot-id="{a.Id}1" data-current-state="{(starred ? "starred" : "none")}">{(starred ? "Unstar" : "Star")}</button>
                    </div>
                    <div wire:click="login({a.Id}, 'phoenix')">Last report: invented</div>
                  </div>
                """;
        }
        var script = $$"""
            var silent = {{(mode == "airlines-silent" ? "true" : "false")}};
            var after = '{{(mode == "airlines-changed-after-pick" ? "/phoenix/airline-changed" : "/phoenix")}}';
            document.querySelectorAll('[wire\\:click]').forEach(function (el) {
              el.addEventListener('click', function () {
                if (silent) return;
                var id = el.getAttribute('wire:click').match(/^login\((\w+)/)[1];
                fetch('/select?airline=' + id, { method: 'POST' }).then(function () { location.href = after; });
              });
            });
            """;
        return Page(context, "airlines.html", script, ("{starred}", Card(shown[0], true)), ("{others}", string.Concat(shown[1..].Select(a => Card(a, false)))));
    }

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
            ("{networks}", string.Concat((mode == "no-network" ? new[] { "Offline", "Other" } : ["Offline", WayPoint.Plugins.ProgramNames.ExampleNetwork, "Other"]).Select(n => $"<div role=\"option\">{n}</div>"))),
            ("{ready}", mode == "not-ready" ? "Checking the flight" : "Ready to dispatch"),
            ("{button}", mode == "no-button" ? "Book" : "Create Booking"));
    }

    private IResult Page(HttpContext context, string file, params (string, string)[] values) => Page(context, file, "", values);

    private IResult Page(HttpContext context, string file, string script, params (string Mark, string Value)[] values)
    {
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        // Every click is told, by the script's too.
        var record = """
            var told = function (e) {
              var el = e.target.closest('button, a, input, select, [role=option], [role=button]') || e.target;
              // What shows of it: a button's hidden words are not its name.
              var name = (el.getAttribute('aria-label') || el.innerText || el.textContent || el.value || el.id || '').trim();
              fetch('/press?on=' + e.type + '&name=' + encodeURIComponent(name), { method: 'POST', keepalive: true });
            };
            ['click', 'mousedown'].forEach(function (type) { document.addEventListener(type, told, true); });
            """;
        // The waits of the page's scripts, shortened with the clock of the window that looks at it. Only setTimeout is:
        // a page that uses setInterval, requestAnimationFrame or Date.now runs unscaled.
        if (faster != 1)
            record = $"(function (wait) {{ window.setTimeout = function (f, ms) {{ return wait(f, ms / {faster.ToString(System.Globalization.CultureInfo.InvariantCulture)}); }}; }})(window.setTimeout.bind(window));\n{record}";
        var html = File.ReadAllText(Path.Combine(folder, file));
        html = html.Replace("{header}", File.ReadAllText(Path.Combine(folder, "header.html")).Replace("{pilot}", Pilot));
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
