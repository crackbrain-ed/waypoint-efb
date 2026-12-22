using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WayPoint.Core.Airports;
using WayPoint.Core.Apps;
using WayPoint.Core.Insights;
using WayPoint.Core.Lock;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Session;

namespace WayPoint.App;

/// <summary>One page and one socket, for this PC only.</summary>
public static class WebServer
{
    private static readonly string[] LoopbackNames = ["127.0.0.1", "localhost", "[::1]"];

    /// <summary>Which listener took a request: the PC's own (loopback) or the phone and tablet one.</summary>
    public enum Where { Pc, Device }

    public sealed record WebParts(SessionWorker Worker, SnapshotHub Hub, TimeSpan BroadcastInterval, string WebRoot, PinLock Pin,
        SetupService? Setup = null, AppsService? Apps = null, HistoryService? History = null, PhoneAccess? Phone = null,
        RealWorldService? RealWorld = null)
    {
        /// <summary>Events for Fly; none in a test that leaves it out.</summary>
        public EventsService? Events { get; init; }

        /// <summary>The airports for search and for the names under codes; none in a test that leaves it out.</summary>
        public AirportDirectory? Airports { get; init; }

        /// <summary>Settings › General › Reset wayPoint; none in a test that leaves it out.</summary>
        public ResetService? Reset { get; init; }

        /// <summary>Settings › About › Restart to update, with what closes wayPoint; none in a test that leaves it out.</summary>
        public (WayPoint.Core.Updates.Updater Updater, Action Exit)? Updates { get; init; }

        /// <summary>The backups of the flight file; none in a test that leaves it out.</summary>
        public BackupService? Backups { get; init; }

        /// <summary>The card "In the sim's tablet"; none in a test that leaves it out.</summary>
        public TabletService? Tablet { get; init; }

        /// <summary>What a report to GitHub is made of; none in a test that leaves it out.</summary>
        public ReportSource? Report { get; init; }

        /// <summary>The plugins this wayPoint was built with; none in a test that leaves it out.</summary>
        public WayPoint.Core.Plugins.PluginRegistry? Plugins { get; init; }

        /// <summary>The pilot's own aircraft profiles; none in a test that leaves it out.</summary>
        public OwnAircraft? Own { get; init; }

        /// <summary>A link pressed in the tablet opens in the PC's browser; none in a test that leaves it out.</summary>
        public PcOpening? Opening { get; init; }
    }

    internal const string WhereItem = "wp-where";

    /// <summary>A request without a stamp counts as the PC's.</summary>
    internal static Where WhereOf(HttpContext context) =>
        context.Items.TryGetValue(WhereItem, out var kept) && kept is Where where ? where : Where.Pc;

    public static WebApplication Build(AppOptions options, SessionWorker worker, SnapshotHub hub, TimeSpan broadcastInterval, string webRoot,
        PinLock pin, SetupService? setup = null, AppsService? apps = null, HistoryService? history = null, PhoneAccess? phone = null) =>
        Build(options, new WebParts(worker, hub, broadcastInterval, webRoot, pin, setup, apps, history, phone));

    public static WebApplication Build(AppOptions options, WebParts parts) =>
        Make(parts, Where.Pc, k =>
        {
            if (options.Bind.Equals("localhost", StringComparison.OrdinalIgnoreCase)) k.ListenLocalhost(options.Port);
            else k.Listen(IPAddress.Parse(options.Bind), options.Port);
        });

    /// <summary>The second listener, for phones and tablets: one private address, behind the device PIN gate.</summary>
    /// <summary>The ports really bound now: the page's, and the phone's while it is served. Null until the page's server runs.</summary>
    public static IReadOnlyCollection<int>? BoundPorts(WebApplication web, PhoneListener phone)
    {
        var page = web.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses.Select(a => new Uri(a).Port).ToList();
        if (page is not { Count: > 0 } || page.Contains(0)) return null;
        return phone.Serving is { } serving ? [.. page, serving.Port] : page;
    }

    public static WebApplication BuildPhone(WebParts parts, IPEndPoint at) => Make(parts, Where.Device, k => k.Listen(at));

    private static WebApplication Make(WebParts parts, Where where, Action<Microsoft.AspNetCore.Server.Kestrel.Core.KestrelServerOptions> listen)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(listen);
        builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(2));
        var app = builder.Build();
        Configure(app, where, parts);
        return app;
    }

    private static string Peer(HttpContext context) =>
        context.Connection.RemoteIpAddress is { } from ? (from.IsIPv4MappedToIPv6 ? from.MapToIPv4() : from).ToString() : "unknown";

    /// <summary>Who may show an answer in a frame: wayPoint's own pages.</summary>
    private const string FramedByItself = "frame-ancestors 'self'";

    /// <summary>
    /// The tablet's version: the sim's pages may show it too, and it loads nothing but wayPoint's own files, on this PC.
    /// data: is for pictures only: the page draws the booked aircraft into the wallpaper itself. The socket is named
    /// because an old browser doesn't count it as 'self'.
    /// </summary>
    private static string TabletPolicy(int port) =>
        "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; "
        + $"connect-src 'self' ws://127.0.0.1:{port}; base-uri 'none'; form-action 'none'; frame-ancestors 'self' coui:";

    /// <summary>
    /// Whether the address, as it was sent, is plainly one under /tablet. Other letter case, dots that lead elsewhere, a
    /// backslash or anything encoded is not: Windows could read such a name as a file of today's page.
    /// </summary>
    private static bool ForTheTablet(HttpContext context)
    {
        var sent = (context.Features.Get<IHttpRequestFeature>()?.RawTarget ?? "").Split('?')[0];
        return sent == context.Request.Path.Value && Regex.IsMatch(sent, @"^/tablet(/[A-Za-z0-9._-]+)*/?\z");
    }

    /// <summary>The one place that sets it. X-Frame-Options can't name the sim, so it stays away from the tablet's answers.</summary>
    private static void SayWhoMayFrame(HttpContext context, Where where)
    {
        var tablet = where == Where.Pc && ForTheTablet(context);
        context.Response.Headers.ContentSecurityPolicy = tablet ? TabletPolicy(context.Connection.LocalPort) : FramedByItself;
        if (!tablet) context.Response.Headers.XFrameOptions = "SAMEORIGIN";
    }

    /// <summary>
    /// The files of today's page. What lies in the folder tablet is not one of them, however the address was written:
    /// it has its own policy.
    /// </summary>
    private sealed class NotTheTablets(string root) : IFileProvider
    {
        private readonly PhysicalFileProvider _files = new(root);
        private readonly string _tablet = Path.Combine(root, "tablet") + Path.DirectorySeparatorChar;

        public IFileInfo GetFileInfo(string path) =>
            _files.GetFileInfo(path) is var file && file.PhysicalPath?.StartsWith(_tablet, StringComparison.OrdinalIgnoreCase) == true ? new NotFoundFileInfo(file.Name) : file;
        public IDirectoryContents GetDirectoryContents(string path) => _files.GetDirectoryContents(path);
        public Microsoft.Extensions.Primitives.IChangeToken Watch(string filter) => _files.Watch(filter);
    }

    /// <summary>The tablet's version of the page: on this PC only, and open while locked, as the start page is.</summary>
    private static void TabletFiles(WebApplication app, Where where, string folder)
    {
        if (where == Where.Device)
        {
            app.UseWhen(c => c.Request.Path.StartsWithSegments("/tablet"), phone => phone.Run(NotFound));
            return;
        }
        // The small app in the sim asks this to learn whether wayPoint runs. It reads nothing.
        PcOnlyRoute(app.MapGet("/tablet/here", (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.NoContent();
        }).WithMetadata(new OpenWhileLocked()), "The tablet in the sim is on the PC.");
        app.UseWhen(c => c.GetEndpoint() is null && ForTheTablet(c), tablet =>
        {
            if (Directory.Exists(folder))
            {
                var files = new PhysicalFileProvider(folder);
                var types = new FileExtensionContentTypeProvider();
                types.Mappings[".ttf"] = "font/ttf";
                tablet.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files, RequestPath = "/tablet" });
                tablet.UseStaticFiles(new StaticFileOptions
                {
                    FileProvider = files, RequestPath = "/tablet", ContentTypeProvider = types,
                    // The other files have a hash in their names.
                    OnPrepareResponse = c => { if (c.File.Name == "index.html") c.Context.Response.Headers.CacheControl = "no-store"; },
                });
            }
            tablet.Run(NotFound);
        });

        static Task NotFound(HttpContext context)
        {
            context.Response.StatusCode = 404;
            return Task.CompletedTask;
        }
    }

    private static void Configure(WebApplication app, Where where, WebParts parts)
    {
        var (worker, hub, broadcastInterval, webRoot, pin, setup, apps, history) =
            (parts.Worker, parts.Hub, parts.BroadcastInterval, parts.WebRoot, parts.Pin, parts.Setup, parts.Apps, parts.History);
        app.Use(async (context, next) =>
        {
            context.Items[WhereItem] = where;
            SayWhoMayFrame(context, where);
            // Kestrel drops every header when a route throws, so the error is answered here, as Kestrel answers it.
            try { await next(); }
            catch (Exception e) when (!context.Response.HasStarted)
            {
                context.Response.Clear();
                context.Response.StatusCode = (e as BadHttpRequestException)?.StatusCode ?? 500;
                if (e is BadHttpRequestException) context.Response.Headers.Connection = "close";
                context.Response.ContentLength = 0;
                SayWhoMayFrame(context, where);
            }
        });

        // A page on any website can reach a localhost port, so Host and Origin are checked.
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            var port = context.Connection.LocalPort;
            var origin = request.Headers.Origin.ToString();
            var guarded = HttpMethods.IsPost(request.Method) || request.Path == "/ws";
            if (where == Where.Device)
            {
                // The cookie goes along by itself, so the address and the Origin must both be this listener's own.
                var local = context.Connection.LocalIpAddress is { } ip ? (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip) : null;
                var mine = $"{local}:{port}";
                if (!string.Equals(request.Host.Value, mine, StringComparison.OrdinalIgnoreCase))
                {
                    await Error(context, 403, "host-refused", "This page is served at the address shown on the PC.");
                    return;
                }
                if (guarded && !origin.Equals($"http://{mine}", StringComparison.OrdinalIgnoreCase))
                {
                    await Error(context, 403, "origin-refused", "This page is served at the address shown on the PC.");
                    return;
                }
                await next();
                return;
            }
            var hosts = LoopbackNames.Select(n => $"{n}:{port}").ToList();
            if (!hosts.Contains(request.Host.Value ?? "", StringComparer.OrdinalIgnoreCase))
            {
                await Error(context, 403, "host-refused", "This page is only served to this PC.");
                return;
            }
            if (guarded && origin.Length > 0 && !hosts.Any(h => origin.Equals($"http://{h}", StringComparison.OrdinalIgnoreCase)))
            {
                await Error(context, 403, "origin-refused", "This page is only served to this PC.");
                return;
            }
            await next();
        });
        app.UseWebSockets();
        if (Directory.Exists(webRoot))
        {
            var files = new NotTheTablets(Path.GetFullPath(webRoot));
            app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
            app.UseStaticFiles(new StaticFileOptions { FileProvider = files });
        }

        TabletFiles(app, where, Path.GetFullPath(Path.Combine(webRoot, "tablet")));

        // Everything from here on is behind the gate: it refuses by default, and only marked endpoints are open.
        LockRoutes.Gate(app, pin, where);
        LockRoutes.Map(app, pin, () => hub.Latest.Wallpaper, where);
        app.MapGet("/api/state", () => Results.Json(hub.Latest, Snapshot.Json));
        // Airports: up to eight for what was typed, and the names of the codes the page shows. Only reads.
        app.MapGet("/api/simbrief/profiles", async (string? type, string? registration) =>
            WayPoint.Core.Aircraft.FlightPick.ParseType(type) is { } known
                ? Results.Json(await worker.ProfilesAsync(known, WayPoint.Core.Aircraft.FlightPick.ParseRegistration(registration)), Snapshot.Json)
                : Refusal(CommandResult.BadType));
        // The same, read again in SimBrief because the pilot pressed.
        app.MapPost("/api/simbrief/profiles/read", async (ProfilesBody? body) =>
            WayPoint.Core.Aircraft.FlightPick.ParseType(body?.Type) is not { } known ? Refusal(CommandResult.BadType)
                : await worker.ReadProfilesAsync(known, WayPoint.Core.Aircraft.FlightPick.ParseRegistration(body!.Registration)) switch
                {
                    ({ } view, _, _) => Results.Json(view, Snapshot.Json),
                    (_, _, { } held) => TooEarly(held),
                    (_, CommandResult.ReadRefused, _) => Failure(409, "profiles-not-read", "SimBrief's profiles could not be read."),
                    var (_, refused, _) => Refusal(refused),
                });
        app.MapGet("/api/airports", (string? q) =>
            Results.Json((parts.Airports?.Search(q) ?? []).Select(AirportView.Of), Snapshot.Json));
        app.MapGet("/api/airports/names", (string? codes) =>
            Results.Json(AirportView.Names(parts.Airports, codes), Snapshot.Json));
        app.MapPost("/api/flights/{id}/resume", (string id, HttpRequest request) =>
            Answered(request, shown => worker.ResumeAsync(id, shown)));
        app.MapPost("/api/flights/{id}/end", (string id, HttpRequest request) =>
            Answered(request, shown => worker.EndAsync(id, shown)));
        app.MapPost("/api/flights", async (HttpRequest request) =>
            await Body<StartRequest>(request) is { } typed
                ? Answer(await worker.StartFlightAsync(typed))
                : Refusal(CommandResult.BadCode)).WithMetadata(new OpensWindow());
        app.MapPost("/api/flights/{id}/done", async (string id, HttpRequest request) =>
            Answer(await worker.DoneAsync(id, (await Body<FinishBody>(request))?.Without == true)));
        app.MapPost("/api/flights/{id}/report/send", async (string id) => Answer(await worker.SendReportAsync(id)));
        app.MapPost("/api/flights/{id}/report/sent", async (string id) => Answer(await worker.ReportSentAsync(id)));
        app.MapPost("/api/flights/{id}/next", async (string id, HttpRequest request) =>
            Answer(await worker.FlyOnAsync(id, (await Body<NextBody>(request))?.Disconnect == true)));
        app.MapPost("/api/flights/{id}/cancel", async (string id) => Answer(await worker.CancelAsync(id)));
        app.MapPost("/api/flights/{id}/end-now", async (string id) => Answer(await worker.EndAsync(id)));
        app.MapGet("/api/flights/{id}/debrief", async (string id) =>
        {
            var (result, debrief) = await worker.DebriefAsync(id);
            if (debrief is not null) return Results.Json(debrief, Snapshot.Json);
            return result == CommandResult.StoreUnavailable
                ? Failure(503, "store-unavailable", "wayPoint can't read the flight file.")
                : Refusal(result);
        });
        app.MapPost("/api/flights/{id}/plan/open", async (string id) => Answer(await worker.OpenPlanPageAsync(id))).WithMetadata(new OpensWindow());
        app.MapGet("/api/events", async (HttpContext c) => parts.Events is { } events
            ? Results.Json(await events.ViewAsync(), WayPoint.Core.Session.Snapshot.Json) : Results.NoContent());
        app.MapPost("/api/events/read", async (HttpContext c) =>
        {
            if (parts.Events is not { } events) return Results.NoContent();
            if (await worker.AtWorkAsync() is var busy and not CommandResult.Ok) return Refusal(busy);
            var (read, held) = await events.ReadNetworkAsync();
            return read ? Results.Json(await events.ViewAsync(), Snapshot.Json)
                : held is not null ? TooEarly(held) : Failure(409, "events-not-read", "VATSIM's events could not be read.");
        });
        // The body says only whether it was pressed: the airline is the one in the settings.
        app.MapPost("/api/airline/events/read", async (ReadListsBody? body) => await worker.ReadEventsAsync(body?.Again == true) switch
        {
            (ListsResult.Ok, _) => Results.Json(worker.EventsView, Snapshot.Json, statusCode: 202),
            var (refused, held) => ReadAnswer(refused, held, worker),
        });
        app.MapGet("/api/airline/lists", () => worker.ListsView is { } view ? Results.Json(view, Snapshot.Json) : Results.NoContent());
        app.MapPost("/api/airline/read", async (ReadListsBody? body) =>
        {
            var (result, held) = await worker.ReadListsAsync(body?.Again == true);
            return ReadAnswer(result, held, worker);
        });
        app.MapPost("/api/airline/aircraft", async (FleetBody? body) => body?.To is not { } to ? Refusal(CommandResult.BadCode)
            : ListsAnswer(await worker.ReadFleetAsync(new(to, body.Callsign, body.Departs), body.Version), worker));
        app.MapPost("/api/airline/show", async () => ListsAnswer(await worker.ShowListsAsync(), worker)).WithMetadata(new OpensWindow());
        app.MapPost("/api/airline/open", async () => Answer(await worker.OpenAirlineAsync())).WithMetadata(new OpensWindow());
        app.MapPost("/api/airline/choose", async () => ListsAnswer(await worker.ChooseAirlineAsync(), worker)).WithMetadata(new OpensWindow());
        // An id as the choice page gives it, and the name it was shown with: anything else is refused before a window opens.
        app.MapPost("/api/airline/switch", async (HttpRequest request) =>
            await Body<SwitchBody>(request) is not { Id: { } id, Name: { Length: > 0 } name } || !WayPoint.Core.Booking.Lists.AirlineCard.IsId(id)
                ? Refusal(CommandResult.BadCode) : ListsAnswer(await worker.SwitchAirlineAsync(id, name), worker)).WithMetadata(new OpensWindow());
        // Four letters and nothing else, before anything is opened. NotThrough: the pilot looked, and the last one did nothing.
        app.MapPost("/api/airline/jumpseat", async (HttpRequest request) =>
            await Body<JumpseatBody>(request) is not { Icao: { } icao } body || !WayPoint.Core.Aircraft.KnownAirports.IsCode(icao) ? Refusal(CommandResult.BadCode)
                : ListsAnswer(await worker.JumpseatAsync(icao, body.NotThrough == true), worker)).WithMetadata(new OpensWindow());
        app.MapPost("/api/flights/{id}/booking/retry", async (string id) => Answer(await worker.RetryBookingAsync(id))).WithMetadata(new OpensWindow());
        app.MapPost("/api/flights/{id}/filing/open", async (string id, HttpRequest request) =>
            Answer(await worker.OpenFilingAsync(id, (await Body<FilingOpenBody>(request))?.Site == true))).WithMetadata(new OpensWindow());
        app.MapPost("/api/flights/{id}/filing/read", async (string id) =>
        {
            var (result, snapshot) = await worker.CheckFilingAsync(id);
            return result == CommandResult.Ok ? Results.Json(snapshot, Snapshot.Json, statusCode: 202) : Refusal(result);
        });
        app.MapPost("/api/flights/{id}/plan/browser", async (string id) => Answer(await worker.UseBrowserAsync(id))).WithMetadata(new OpensWindow());
        app.MapPost("/api/flights/{id}/plan/read", async (string id, HttpRequest request) =>
            (await Body<ReadBody>(request))?.Reason switch
            {
                "made" when worker.PlanHeld is { } held => TooEarly(held),
                "made" => Answer(await worker.PlanReadAsync(id, ReadReason.MadeThePlan)),
                _ => Refusal(CommandResult.ReadRefused),
            });
        app.MapPost("/api/flights/{id}/plan/use", async (string id, HttpRequest request) =>
            Answer(await worker.UseOfferedPlanAsync(id, (await Body<UsePlanBody>(request))?.RequestId)));
        // "Check SimBrief for a plan" on Fly: one press, one read.
        app.MapPost("/api/plan/check", async () =>
        {
            var (result, snapshot, held) = await worker.CheckPlanAsync();
            return held is not null ? TooEarly(held) : Answer((result, snapshot));
        });
        app.MapPost("/api/flights/{id}/plan/use-airports", async (string id, HttpRequest request) =>
            await Body<ShownPlan>(request) is { } shown
                ? Answer(await worker.UsePlanAirportsAsync(id, shown))
                : Refusal(CommandResult.QuestionChanged));
        app.MapPost("/api/flights/{id}/asks/{ask}/skip", async (string id, string ask) =>
            AskNamed(ask) is { } named ? Answer(await worker.SkipAskAsync(id, named)) : Refusal(CommandResult.NoAsk));
        app.MapPost("/api/flights/{id}/asks/{ask}/done", async (string id, string ask) =>
            AskNamed(ask) is { } named ? Answer(await worker.DoneAskAsync(id, named)) : Refusal(CommandResult.NoAsk));
        app.MapPost("/api/flights/{id}/starting/anyway", async (string id) => Answer(await worker.StartAnywayAsync(id)));
        // The same press, as a page from before 1.0.5 sends it.
        app.MapPost("/api/flights/{id}/starting/retry", async (string id) => Answer(await worker.StartRestAsync(id)));
        app.MapPost("/api/flights/{id}/starting/rest", async (string id) => Answer(await worker.StartRestAsync(id)));
        app.MapPost("/api/closing/keep", async (HttpRequest request) =>
            (await Body<KeepBody>(request))?.Round is { } round
                ? Answer(await worker.KeepToolsOpenAsync(round)) : Refusal(CommandResult.ClosingOver));
        app.MapPost("/api/flights/{id}/pegasus/leave", async (string id, HttpRequest request) =>
            (await Body<KeepBody>(request))?.Round is { } round
                ? Answer(await worker.LeavePegasusAsync(id, round)) : Refusal(CommandResult.PegasusOver));
        app.MapPost("/api/flights/{id}/pegasus/open", async (string id) => Answer(await worker.OpenPegasusAsync(id))).WithMetadata(new OpensWindow());
        app.MapPost("/api/flights/{id}/vpilot/stop", async (string id, HttpRequest request) =>
            (await Body<KeepBody>(request))?.Round is { } round
                ? Answer(await worker.StopVPilotAsync(id, round)) : Refusal(CommandResult.VPilotOver));
        app.MapPost("/api/flights/{id}/vpilot/anyway", async (string id) => Answer(await worker.ConnectAnywayAsync(id)));
        app.MapPost("/api/flights/{id}/vpilot/again", async (string id) => Answer(await worker.ConnectAgainAsync(id)));
        app.MapPost("/api/flights/{id}/away/{press}", async (string id, string press) =>
            press.All(char.IsAsciiLetterLower) && Enum.TryParse<AwayPress>(press, true, out var named)
                ? Answer(await worker.AwayAsync(id, named)) : Refusal(CommandResult.AwayOver));
        app.MapPost("/api/flights/{id}/messages/clear", async (string id) => Answer(await worker.ClearMessagesAsync(id)));
        app.MapPost("/api/flights/{id}/network/track", async (string id) => Answer(await worker.TrackAsync(id))).WithMetadata(new OpensWindow());
        InsightsRoutes(app, worker);
        app.MapPost("/api/sessions/check", async () => Answer(await worker.CheckSessionsAsync()));
        app.MapPost("/api/sessions/{site}/sign-in", async (string site) => site switch
        {
            "vamsys" => Answer(await worker.SignInAsync(SessionSite.Vamsys)),
            "vatsim" => Answer(await worker.SignInAsync(SessionSite.Vatsim)),
            _ => Refusal(CommandResult.UnknownSite),
        }).WithMetadata(new OpensWindow());
        if (setup is not null) SetupRoutes(app, setup, worker, apps, history, parts.RealWorld, parts.Plugins);
        if (setup is not null && parts.RealWorld is { } realWorld) RealRoutes(app, realWorld, setup, apps, parts.Plugins);
        if (history is not null) HistoryRoutes(app, history);
        if (apps is not null) AppRoutes(app, apps, worker);
        if (parts.Phone is { } phone) PhoneRoutes.Map(app, phone, pin, where);
        if (parts.Reset is { } reset) ResetRoutes(app, reset);
        if (parts.Updates is { } updates) UpdateRoutes(app, updates.Updater, updates.Exit);
        if (parts.Report is { } report) ReportRoutes.Map(app, report, hub);
        if (parts.Backups is { } backups) BackupRoutes.Map(app, backups);
        if (parts.Plugins is { } plugins) PluginRoutes.Map(app, plugins, setup is null ? null : new SavedSettings(setup, () => hub.Latest.Sessions), parts.Own);
        if (parts.Tablet is { } tablet) TabletRoutes.Map(app, tablet);
        if (parts.Opening is { } opening) OpenRoutes.Map(app, opening, hub, setup, parts.Events);
        app.Map("/ws", context => Socket(context, hub, pin, where, broadcastInterval, app.Lifetime.ApplicationStopping));
    }

    private sealed record ResetBody(string? Kind, string? Word, bool? Copy);

    /// <summary>Reset wayPoint: only on the PC, never during a flight, Erase everything only with the word typed.</summary>
    private static void ResetRoutes(WebApplication app, ResetService reset)
    {
        const string OnThePc = "wayPoint is reset on the PC.";
        PcOnlyRoute(app.MapGet("/api/reset", () => Results.Json(reset.Now(), Snapshot.Json)), OnThePc);
        PcOnlyRoute(app.MapPost("/api/reset", async (HttpRequest request) =>
        {
            if (await Body<ResetBody>(request) is not { Kind: { } name } body
                || !Enum.TryParse<WayPoint.Core.Reset.ResetKind>(name, ignoreCase: true, out var kind)) return BadRequest();
            var (result, copy) = await reset.ResetAsync(kind, body.Word, body.Copy == true);
            return result switch
            {
                ResetService.Result.Restarting => Results.Json(new { restarting = true, copy }, Snapshot.Json, statusCode: 202),
                ResetService.Result.FlightOpen => Failure(409, "flight-open", ResetService.FlightOpenReason),
                ResetService.Result.WordMissing => Failure(400, "word-missing", $"Type {ResetService.EraseWord} to erase everything. Nothing was changed."),
                ResetService.Result.CopyClosed => Failure(409, "copy-closed", "No place was chosen for the copy. Nothing was reset."),
                _ => Failure(503, "copy-failed", "The copy could not be saved there. Nothing was reset."),
            };
        }).WithMetadata(new OpensWindow()), OnThePc);
    }

    /// <summary>Check now, Later, and Update and restart: only on the PC; the last never during a flight. Each answers with what the updater says.</summary>
    private static void UpdateRoutes(WebApplication app, WayPoint.Core.Updates.Updater updater, Action exit)
    {
        const string OnThePc = "wayPoint is updated on the PC.";
        IResult Now(int status = 200) => Results.Json(updater.View, Snapshot.Json, statusCode: status);
        PcOnlyRoute(app.MapPost("/api/update/check", async (CancellationToken ct) => await updater.CheckAsync(ct) is { } held ? TooEarly(held) : Now()), OnThePc);
        PcOnlyRoute(app.MapPost("/api/update/later", () => { updater.Later(); return Now(); }), OnThePc);
        PcOnlyRoute(app.MapPost("/api/update/install", () => updater.Install(exit) switch
        {
            WayPoint.Core.Updates.Updater.Result.Started => Now(202),
            WayPoint.Core.Updates.Updater.Result.FlightOpen => Failure(409, "flight-open", WayPoint.Core.Updates.Updater.FlightOpenReason),
            _ => Failure(409, "nothing-ready", WayPoint.Core.Updates.Updater.NothingReadyReason),
        }), OnThePc);
    }

    private sealed record ReadBody(string? Reason);
    private sealed record UsePlanBody(string? RequestId);
    private sealed record FilingOpenBody(bool? Site);
    private sealed record ReadListsBody(bool? Again);
    private sealed record ProfilesBody(string? Type, string? Registration);
    private sealed record JumpseatBody(string? Icao, bool? NotThrough);
    private sealed record SwitchBody(string? Id, string? Name);
    private sealed record FleetBody(string? To, string? Callsign, string? Departs, string? Version);
    private sealed record GoalsBody(GoalChoice[]? Goals, string? Version);
    private sealed record MuteBody(string? Topic, bool? ForGood);
    private sealed record UnmuteBody(string? Topic);
    private sealed record KeepBody(int? Round);
    private sealed record NextBody(bool? Disconnect);
    /// <param name="Without">"Finish without it": the Pegasus report was not seen as sent.</param>
    private sealed record FinishBody(bool? Without);
    private sealed record ScenariosBody(string[]? Scenarios, string? Version);
    private sealed record ToolsBody(string[]? Ticked, string? Version);
    private sealed record SimBriefBody(string? Value, string? From, string? Version);
    private sealed record SkipBody(string? Version);
    private sealed record VatsimBody(string? Value, string? Version);
    private sealed record VatsimIdBody(string? Value, string? Version, string? History);
    private sealed record VatsimSkipBody(string? Version, string? History);
    private sealed record BringInBody(string? Preview);
    private sealed record DoneBody(bool? Later, string? Version);
    private sealed record ClosingBody(bool? On, string? Version);
    private sealed record ClosingToolBody(string? Id, bool? Close, string? Version);
    private sealed record WindowBody(bool? On, string? Version);
    private sealed record OwnWindowBody(bool? On, bool? KeepAwake, string? Version);
    private sealed record PegasusBody(bool? On, string? Version);
    private sealed record StartingBody(bool? On, string? Version);
    private sealed record StartingToolBody(string? Id, bool? Start, string? Version);
    private sealed record WallpaperBody(string? Picture, int? Strength, string? Tint, bool? PlainInFlight, bool? ShowAircraft, string? Version,
        int? PanelOpacity = null, bool? ShowTips = null, bool? ReduceMotion = null);
    private sealed record NotificationsBody(bool? NeedsYou, bool? Countdown, bool? FlightDone, string? Version, bool? Updates = null,
        bool? AtcAhead = null, bool? AtcOnline = null, bool? AtcMessages = null, bool? OffVatsim = null, bool? Away = null);
    private sealed record RemoveWallpaperBody(string? Id, string? Version);

    private static AskId? AskNamed(string ask) =>
        Enum.GetValues<AskId>().Where(a => JsonNamingPolicy.CamelCase.ConvertName(a.ToString()) == ask).Select(a => (AskId?)a).FirstOrDefault();

    /// <summary>A route only a page on this PC may use: it changes which programs wayPoint starts.</summary>
    internal sealed class PcOnly;

    /// <summary>The PC's own listener, and a loopback address on it. A page on the PC that opens the home-network address is a device.</summary>
    internal static bool FromThisPc(HttpContext context) =>
        WhereOf(context) == Where.Pc && context.Connection.RemoteIpAddress is { } from && IPAddress.IsLoopback(from);

    private const string AppsOnThePc = "Changes to your apps are made on the PC.";

    internal static ValueTask<object?> OnThisPc(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        OnThisPc(AppsOnThePc)(context, next);

    private static Func<EndpointFilterInvocationContext, EndpointFilterDelegate, ValueTask<object?>> OnThisPc(string message) =>
        async (context, next) => FromThisPc(context.HttpContext) ? await next(context) : Failure(403, "pc-only", message);

    internal static void PcOnlyRoute(RouteHandlerBuilder route, string message = AppsOnThePc) =>
        route.WithMetadata(new PcOnly()).AddEndpointFilter(async (context, next) => await OnThisPc(message)(context, next));

    /// <summary>The setup view for one connection: what it may change depends on where it is.</summary>
    private sealed class SetupAnswer(SetupService setup, AppsService? apps, bool look = false) : IResult
    {
        public Task ExecuteAsync(HttpContext context)
        {
            var view = look ? setup.Look() : setup.View();
            if (apps is not null)
            {
                var found = apps.View(FromThisPc(context));
                view = view with { Apps = found, Flows = setup.Flows(apps.Facts(found)) };
            }
            return Results.Json(view, Snapshot.Json).ExecuteAsync(context);
        }
    }

    private sealed record ScanBody(string? Version);
    private sealed record SwapBody(string? To, string? Version);
    /// <param name="Up">Towards the first; null is refused.</param>
    private sealed record MoveBody(string? Scenario, string? Id, bool? Up, string? Version);
    /// <param name="Forget">Forget the app; nothing else may be asked with it.</param>
    private sealed record AppBody(string? Id, bool? On, AppMoment? Moment, bool? Close, string? Options, string? Version, bool? Forget = null);
    private sealed record NoticeBody(bool? Start);

    private static IResult AppRefusal(AppResult result) => result switch
    {
        AppResult.UnknownApp => Failure(400, "unknown-app", "wayPoint doesn't know that app. Scan again."),
        AppResult.OwnRules => Failure(409, "own-rules", "wayPoint starts and closes this one by its own rules."),
        AppResult.NoOptions => Failure(400, "no-options", "Only an app you added has start options. Nothing was changed."),
        AppResult.BadOptions => Failure(400, "bad-options", StartOptions.Refused),
        AppResult.NotAProgram => Failure(400, "not-a-program", "Pick a program file (.exe) on this PC."),
        AppResult.FileUnreadable => Failure(503, "app-unreadable", "wayPoint can't read that program's file. Nothing was changed."),
        AppResult.DialogOpen => Failure(409, "dialog-open", "The file window is already open on the PC."),
        AppResult.NoDialog => Failure(503, "no-dialog", "wayPoint can't open the file window."),
        AppResult.SetupChanged => Failure(409, "setup-changed",
            "Your setup has changed since this page showed it. Nothing was saved: check it and try again."),
        _ => Failure(503, "settings-unavailable", "wayPoint can't save your setup. Nothing was changed."),
    };

    private static void AppRoutes(WebApplication app, AppsService apps, SessionWorker worker)
    {
        PcOnlyRoute(app.MapGet("/api/apps/choices", async (string? from) =>
            from is "installed" or "running" ? Results.Json(await apps.ChoicesAsync(from), Snapshot.Json) : BadRequest()));
        PcOnlyRoute(app.MapPost("/api/apps/browse", async () =>
        {
            var (result, picked) = await apps.BrowseAsync();
            return result == AppResult.Ok ? Results.Json(new { app = picked }, Snapshot.Json) : AppRefusal(result);
        }).WithMetadata(new OpensWindow()));
        PcOnlyRoute(app.MapPost("/api/apps/notices/{key}", async (string key, HttpRequest request) =>
            await Body<NoticeBody>(request) is { Start: { } start } ? Answer(await worker.AnswerAppAsync(key, start)) : BadRequest()));
    }

    private sealed record Fr24Body(string? Token, string? Version);
    private sealed record Fr24VersionBody(string? Version);
    private sealed record CeilingBody(int? Ceiling, string? Version);

    private static IResult RealRefusal(RealOutcome outcome, int ceiling, bool compare) => outcome.Result switch
    {
        RealResult.BadFormat => Failure(400, "fr24-bad-format", "That does not look like a Flightradar24 token."),
        RealResult.BadKey when compare => Failure(400, "fr24-bad-key", "Flightradar24 did not accept the key. Nothing was fetched."),
        RealResult.BadKey => Failure(400, "fr24-bad-key", "Flightradar24 did not accept this token. Nothing was saved."),
        RealResult.Unreachable when compare => Failure(503, "real-unreachable", "The real flight's source did not answer. Try again."),
        RealResult.Unreachable => Failure(503, "fr24-unreachable", "Flightradar24 did not answer. Nothing was saved; try again."),
        RealResult.NotSaved => Failure(503, "fr24-not-saved", "The key could not be saved on this PC."),
        RealResult.NotRemoved => Failure(503, "fr24-not-removed", "The key could not be removed. Try again."),
        RealResult.SetupChanged => Failure(409, "setup-changed",
            "Your setup has changed since this page showed it. Nothing was saved: check it and try again."),
        RealResult.NoFlight => Failure(404, "no-flight", "wayPoint has no such flight."),
        RealResult.NotCompleted => Failure(409, "not-completed", "This flight is not finished yet."),
        RealResult.NoTwin => Failure(409, "real-no-twin", "There is no real flight to compare with."),
        RealResult.NoKey => Failure(409, "real-no-key", "Add a Flightradar24 key in Settings, Plugins to compare with the real flight."),
        RealResult.SettingsUnread => Failure(409, "real-settings-unread", "wayPoint has not read your settings yet. Nothing was fetched."),
        RealResult.Ceiling => Failure(409, "real-ceiling", $"This would pass your monthly ceiling of {ceiling:N0} credits."),
        RealResult.Busy => Failure(409, "real-busy", "The comparison is being fetched already."),
        RealResult.RateLimited => Results.Json(new { error = new { code = "real-rate-limited", message = outcome.Words ?? "The source asked wayPoint to wait. Try again later." }, waitSeconds = outcome.WaitSeconds }, statusCode: 429),
        RealResult.DailyLimit => Results.Json(new { error = new { code = "adsblol-daily-limit", message = "The free source's daily limit is reached. Try again later." }, waitSeconds = outcome.WaitSeconds }, statusCode: 429),
        _ => Failure(503, "store-unavailable", "wayPoint can't read the flight file."),
    };

    /// <summary>The key's routes are for the PC alone: the token is a paid account's secret.</summary>
    private static void RealRoutes(WebApplication app, RealWorldService real, SetupService setup, AppsService? apps, PluginRegistry? plugins)
    {
        const string onThePc = "The Flightradar24 key is changed on the PC.";
        PcOnlyRoute(app.MapPost("/api/setup/fr24", async (HttpRequest request) =>
        {
            if (await Body<Fr24Body>(request) is not { } body) return BadRequest();
            var (outcome, _) = await real.SaveKeyAsync(Checked(plugins, SavedSettings.Fr24Key, body.Token), body.Version);
            return outcome.Result == RealResult.Ok ? new SetupAnswer(setup, apps) : RealRefusal(outcome, setup.Settings.Fr24Ceiling, false);
        }), onThePc);
        PcOnlyRoute(app.MapPost("/api/setup/fr24/remove", async (HttpRequest request) =>
        {
            if (await Body<Fr24VersionBody>(request) is not { } body) return BadRequest();
            var (outcome, _) = await real.RemoveKeyAsync(body.Version);
            return outcome.Result == RealResult.Ok ? new SetupAnswer(setup, apps) : RealRefusal(outcome, setup.Settings.Fr24Ceiling, false);
        }), onThePc);
        app.MapPost("/api/setup/fr24/usage", async () =>
        {
            await real.AccountAsync(true);
            return (IResult)new SetupAnswer(setup, apps);
        });
        app.MapPost("/api/flights/{id}/real/compare", async (string id) =>
        {
            var outcome = await real.CompareAsync(id);
            return outcome.Result == RealResult.Ok ? Results.Json(new { ok = true }) : RealRefusal(outcome, setup.Settings.Fr24Ceiling, true);
        });
    }

    /// <summary>What was typed, if it is what the plugin with this saved value declares; else an empty text, which today's code refuses in its own words.</summary>
    private static string Checked(PluginRegistry? plugins, string saved, string? typed) => typed is not null && Fits(plugins, saved, typed) ? typed : "";

    private static bool Fits(PluginRegistry? plugins, string saved, object value) =>
        plugins?.Declared(saved) is not { } declared || SettingCheck.Fits(declared.Manifest, declared.Setting, value);

    private static void SetupRoutes(WebApplication app, SetupService setup, SessionWorker worker, AppsService? apps,
        HistoryService? history, RealWorldService? real, PluginRegistry? plugins)
    {
        app.MapPost("/api/setup/fr24-ceiling", async (HttpRequest request) =>
        {
            if (await Body<CeilingBody>(request) is not { Ceiling: { } ceiling } body) return BadRequest();
            var result = await setup.Fr24CeilingAsync(Fits(plugins, SavedSettings.Fr24Ceiling, ceiling) ? ceiling : -1, body.Version);
            if (result == SetupResult.Ok && real is not null) await real.KeyOrCeilingChanged();
            return result switch
            {
                SetupResult.Ok => new SetupAnswer(setup, apps),
                SetupResult.BadCeiling => Failure(400, "bad-ceiling", "Choose a whole number of credits from 0 to 100,000."),
                SetupResult.SetupChanged => Failure(409, "setup-changed",
                    "Your setup has changed since this page showed it. Nothing was saved: check it and try again."),
                _ => Failure(503, "settings-unavailable", "wayPoint can't save your setup. Nothing was changed."),
            };
        });
        if (apps is not null)
        {
            PcOnlyRoute(app.MapPost("/api/setup/apps/scan", async () =>
            {
                await apps.ScanAsync();
                return (IResult)new SetupAnswer(setup, apps);
            }));
            PcOnlyRoute(app.MapPost("/api/setup/flows/swap", async (HttpRequest request) =>
            {
                if (await Body<SwapBody>(request) is not { } body) return BadRequest();
                var result = await apps.SwapWeatherAsync(body.To, body.Version);
                return result == AppResult.Ok ? new SetupAnswer(setup, apps) : AppRefusal(result);
            }));
            PcOnlyRoute(app.MapPost("/api/setup/flows/move", async (HttpRequest request) =>
            {
                if (await Body<MoveBody>(request) is not { Scenario: { } scenario, Id: { } id, Up: { } up } body) return BadRequest();
                if (!WayPoint.Core.Setup.Tools.Scenarios.Contains(scenario)) return Refusal(CommandResult.UnknownScenario);
                var result = await apps.MoveAsync(scenario, id, up, body.Version);
                return result == AppResult.Ok ? new SetupAnswer(setup, apps) : AppRefusal(result);
            }));
            PcOnlyRoute(app.MapPost("/api/setup/flows/suggested", async (HttpRequest request) =>
            {
                if (await Body<ScanBody>(request) is not { } body) return BadRequest();
                var result = await apps.SuggestedOrderAsync(body.Version);
                return result == AppResult.Ok ? new SetupAnswer(setup, apps) : AppRefusal(result);
            }));
            PcOnlyRoute(app.MapPost("/api/setup/apps/app", async (HttpRequest request) =>
            {
                if (await Body<AppBody>(request) is not { Id: { } id } body || (body.Moment is { } m && !Enum.IsDefined(m)))
                    return BadRequest();
                var change = new AppChange(body.On, body.Moment, body.Close, body.Options);
                if (body.Forget == true && change != new AppChange(null, null, null)) return BadRequest();
                var result = body.Forget == true ? await apps.ForgetAsync(id, body.Version) : await apps.ChangeAsync(id, change, body.Version);
                return result == AppResult.Ok ? new SetupAnswer(setup, apps) : AppRefusal(result);
            }));
        }
        // The switch turned on is looked into at once; the answer does not wait for it. Not from the service's Changed:
        // a settings file read late fires that too.
        // Turned off, it is answered once what it takes back has ended.
        async Task<IResult> Switched(SetupResult result, bool on, SessionSite site)
        {
            if (result == SetupResult.Ok && on) worker.CheckSessions(site);
            return await Applied(result);
        }

        // For the settings that can take back a press, in Pegasus or in one of wayPoint's windows: answered once it is ended.
        async Task<IResult> Applied(SetupResult result)
        {
            if (result == SetupResult.Ok) await worker.SettingAppliedAsync();
            return Told(result);
        }
        IResult Told(SetupResult result) => result switch
        {
            SetupResult.Ok => new SetupAnswer(setup, apps),
            SetupResult.UnknownScenario => Refusal(CommandResult.UnknownScenario),
            SetupResult.UnknownTool => Failure(400, "unknown-tool", "wayPoint doesn't know that tool."),
            SetupResult.BadIdentifier => Failure(400, "bad-identifier", "Type your SimBrief name or pilot ID."),
            SetupResult.BadVatsimId => Failure(400, "bad-vatsim-id", "Digits only: the number you sign in to VATSIM with."),
            SetupResult.BadAirlineSite => Failure(400, "bad-airline-site", "That is not a site address. Copy it from the address bar; it starts with https."),
            SetupResult.UnknownWallpaper => Failure(400, "unknown-wallpaper", "wayPoint doesn't know that wallpaper. Nothing was changed."),
            SetupResult.BadCeiling => Failure(400, "bad-ceiling", "Choose a whole number of credits from 0 to 100,000."),
            SetupResult.BadPanel => Failure(400, "bad-panel", "Panels go from 70 to 100 %."),
            SetupResult.BadTint => Failure(400, "bad-tint", "Pick a tint from 0 to 90 % and one of the colours. Nothing was changed."),
            SetupResult.NotAPicture => Failure(400, "not-a-picture", "That file is not a picture wayPoint can use. Nothing was saved."),
            SetupResult.BadPictureName => Failure(400, "bad-picture-name", "That file name can't be used. Nothing was saved."),
            SetupResult.PictureTooLarge => Failure(413, "picture-too-large", "The picture is too large: 20 MB at most. Nothing was saved."),
            SetupResult.WallpapersFull => Failure(409, "wallpapers-full", "You have six pictures. Remove one to add another."),
            SetupResult.PictureNotRemoved => Failure(503, "picture-not-removed", "wayPoint can't delete that picture now. Try again."),
            SetupResult.SetupChanged => Failure(409, "setup-changed",
                "Your setup has changed since this page showed it. Nothing was saved: check it and try again."),
            _ => Failure(503, "settings-unavailable", "wayPoint can't save your setup. Nothing was changed."),
        };
        app.MapGet("/api/setup", IResult () => new SetupAnswer(setup, apps, look: true));
        app.MapPost("/api/setup/scenarios", async (HttpRequest request) =>
            await Body<ScenariosBody>(request) is { Scenarios: { } picked } body
                ? Told(await setup.ScenariosAsync(picked, body.Version)) : Told(SetupResult.UnknownScenario));
        app.MapPost("/api/setup/tools", async (HttpRequest request) =>
            await Body<ToolsBody>(request) is { Ticked: { } ticked } body
                ? await Applied(await setup.ToolsAsync(ticked, body.Version)) : Told(SetupResult.UnknownTool));
        app.MapPost("/api/setup/simbrief", async (HttpRequest request) =>
        {
            var body = await Body<SimBriefBody>(request);
            if (body?.Value is not { } value || body.From is not ("firstRun" or "connections")) return Told(SetupResult.BadIdentifier);
            var reason = body.From == "firstRun" ? ReadReason.FirstRunProof : ReadReason.ConnectionsSave;
            return Told(await setup.SimBriefAsync(Checked(plugins, SavedSettings.SimBrief, value), body.Version, reason, CancellationToken.None));
        });
        app.MapPost("/api/setup/simbrief/skip", async (HttpRequest request) =>
            await Applied(await setup.SkipSimBriefAsync((await Body<SkipBody>(request))?.Version)));
        app.MapPost("/api/setup/simbrief/make", async (HttpRequest request) =>
            await Body<WindowBody>(request) is { On: { } on } body ? await Applied(await setup.MakePlanAsync(on, body.Version)) : BadRequest());
        app.MapPost("/api/setup/simbrief/browser", async (HttpRequest request) =>
            await Body<WindowBody>(request) is { On: { } on } body ? await Applied(await setup.SimBriefInBrowserAsync(on, body.Version)) : BadRequest());
        // The imported history belongs to an ID: its service asks what becomes of it before the ID changes.
        async Task<IResult> VatsimId(string? typed, string? shown, string? choice)
        {
            if (history is null)
                return await Applied(typed is null ? await setup.SkipVatsimAsync(shown) : await setup.VatsimAsync(typed, shown));
            var (result, saved) = await history.ChangeIdAsync(typed, shown, choice);
            // Also when the history could not be removed: the ID is saved by then.
            if (saved == SetupResult.Ok) await worker.SettingAppliedAsync();
            return result == HistoryResult.Ok ? Told(saved) : HistoryRefusal(result);
        }
        app.MapPost("/api/setup/vatsim", async (HttpRequest request) =>
            await Body<VatsimIdBody>(request) is { Value: { } value } body
                ? await VatsimId(Checked(plugins, SavedSettings.Vatsim, value), body.Version, body.History) : Told(SetupResult.BadVatsimId));
        app.MapPost("/api/setup/vatsim/skip", async (HttpRequest request) =>
        {
            var body = await Body<VatsimSkipBody>(request);
            return await VatsimId(null, body?.Version, body?.History);
        });
        app.MapPost("/api/setup/vatsim/window", async (HttpRequest request) =>
            await Body<WindowBody>(request) is { On: { } on } body
                ? await Switched(await setup.FileForMeAsync(on, body.Version), on, SessionSite.Vatsim)
                : Failure(400, "bad-request", "wayPoint didn't understand that. Nothing was changed."));
        app.MapPost("/api/setup/vpilot/connect", async (HttpRequest request) =>
            await Body<WindowBody>(request) is { On: { } on } body
                ? Told(await setup.ConnectForMeAsync(on, body.Version))
                : Failure(400, "bad-request", "wayPoint didn't understand that. Nothing was changed."));
        app.MapPost("/api/setup/airline", async (HttpRequest request) =>
            await Body<VatsimBody>(request) is { Value: { } value } body
                ? await Applied(await setup.AirlineAsync(Checked(plugins, SavedSettings.Airline, value), body.Version)) : Told(SetupResult.BadAirlineSite));
        app.MapPost("/api/setup/airline/skip", async (HttpRequest request) =>
            await Applied(await setup.SkipAirlineAsync((await Body<SkipBody>(request))?.Version)));
        app.MapPost("/api/setup/airline/window", async (HttpRequest request) =>
            await Body<WindowBody>(request) is { On: { } on } body
                ? await Switched(await setup.BookForMeAsync(on, body.Version), false, SessionSite.Vamsys)
                : Failure(400, "bad-request", "wayPoint didn't understand that. Nothing was changed."));
        app.MapPost("/api/setup/done", async (HttpRequest request) =>
            await Body<DoneBody>(request) is { Later: { } later } body
                ? Told(await setup.DoneAsync(later, body.Version)) : BadRequest());
        PcOnlyRoute(app.MapPost("/api/setup/window", async (HttpRequest request) =>
            await Body<OwnWindowBody>(request) is { } body && (body.On ?? body.KeepAwake) is not null
                ? Told(await setup.WindowAsync(body.On, body.KeepAwake, body.Version)) : BadRequest()), "Window settings are changed on the PC.");
        app.MapPost("/api/setup/charts", async (HttpRequest request) =>
            await Body<WindowBody>(request) is { On: { } on } body
                ? Told(await setup.ChartsButtonAsync(on, body.Version)) : BadRequest());
        app.MapPost("/api/setup/briefing", async (HttpRequest request) =>
            await Body<WindowBody>(request) is { On: { } figures } body
                ? Told(await setup.BriefingAsync(figures, body.Version)) : BadRequest());
        app.MapPost("/api/setup/closing", async (HttpRequest request) =>
            await Body<ClosingBody>(request) is { On: { } on } body
                ? Told(await setup.ClosingAsync(on, body.Version)) : BadRequest());
        app.MapPost("/api/setup/closing/tool", async (HttpRequest request) =>
            await Body<ClosingToolBody>(request) is { Close: { } close } body
                ? Told(await setup.ClosingToolAsync(body.Id!, close, body.Version)) : BadRequest());
        app.MapPost("/api/setup/pegasus", async (HttpRequest request) =>
            await Body<PegasusBody>(request) is { On: { } on } body
                ? await Applied(await setup.PegasusAsync(on, body.Version)) : BadRequest());
        app.MapPost("/api/setup/pegasus/submit", async (HttpRequest request) =>
            await Body<PegasusBody>(request) is { On: { } on } body
                ? await Applied(await setup.PegasusSubmitAsync(on, body.Version)) : BadRequest());
        app.MapPost("/api/setup/starting", async (HttpRequest request) =>
            await Body<StartingBody>(request) is { On: { } on } body
                ? Told(await setup.StartingAsync(on, body.Version)) : BadRequest());
        app.MapPost("/api/setup/starting/tool", async (HttpRequest request) =>
            await Body<StartingToolBody>(request) is { Start: { } start } body
                ? Told(await setup.StartingToolAsync(body.Id!, start, body.Version)) : BadRequest());

        // Wallpapers may be managed from any signed-in device: behind the PIN gate, not PcOnly.
        app.MapPost("/api/setup/wallpaper", async (HttpRequest request) =>
            await Body<WallpaperBody>(request) is { } body
                && (body.Picture is not null || body.Strength is not null || body.Tint is not null || body.PlainInFlight is not null
                    || body.ShowAircraft is not null || body.PanelOpacity is not null || body.ShowTips is not null || body.ReduceMotion is not null)
                ? Told(await setup.WallpaperAsync(body.Picture, body.Strength, body.Tint, body.PlainInFlight, body.ShowAircraft, body.Version, body.PanelOpacity, body.ShowTips, body.ReduceMotion)) : BadRequest());
        app.MapPost("/api/setup/notifications", async (HttpRequest request) =>
            await Body<NotificationsBody>(request) is { } body
                && (body.NeedsYou ?? body.Countdown ?? body.FlightDone ?? body.Updates ?? body.AtcAhead ?? body.AtcOnline ?? body.AtcMessages ?? body.OffVatsim ?? body.Away) is not null
                ? Told(await setup.NotificationsAsync(body.NeedsYou, body.Countdown, body.FlightDone, body.Version, body.Updates,
                    body.AtcAhead, body.AtcOnline, body.AtcMessages, body.OffVatsim, body.Away)) : BadRequest());
        app.MapPost("/api/setup/wallpapers/add", async (HttpRequest request) =>
        {
            if (!request.HasFormContentType) return BadRequest();
            IFormCollection form;
            try
            {
                // Held in memory: by default ASP.NET buffers an upload in a file in the Windows temp folder.
                form = await request.ReadFormAsync(new FormOptions { MemoryBufferThreshold = 30_000_000 });
            }
            catch (BadHttpRequestException e) when (e.StatusCode == 413) { return Told(SetupResult.PictureTooLarge); }
            catch (Exception e) when (e is InvalidDataException or IOException) { return BadRequest(); }
            if (form.Files["picture"] is not { } picture || form.Files["thumb"] is not { } thumb) return BadRequest();
            if (Pathed(picture.FileName) || Pathed(thumb.FileName)) return Told(SetupResult.BadPictureName);
            return Told(await setup.AddWallpaperAsync(await Bytes(picture), await Bytes(thumb)));
        });
        app.MapPost("/api/setup/wallpapers/remove", async (HttpRequest request) =>
            await Body<RemoveWallpaperBody>(request) is { Id: { } id } body
                ? Told(await setup.RemoveWallpaperAsync(id, body.Version)) : BadRequest());
        app.MapGet("/api/wallpapers/{id}", (string id, HttpContext context) => Jpeg(setup.Wallpapers?.Picture(id), context));
        app.MapGet("/api/wallpapers/{id}/thumb", (string id, HttpContext context) => Jpeg(setup.Wallpapers?.Thumb(id), context));
    }

    /// <summary>A file name that reads as a path. It is refused, and never stored, logged or echoed.</summary>
    private static bool Pathed(string name) => name.IndexOfAny(['/', '\\', ':']) >= 0 || name.Contains("..");

    private static async Task<byte[]> Bytes(IFormFile file)
    {
        using var copy = new MemoryStream();
        await file.CopyToAsync(copy);
        return copy.ToArray();
    }

    private static IResult Jpeg(byte[]? bytes, HttpContext context)
    {
        if (bytes is null) return Failure(404, "no-wallpaper", "No picture.");
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        return Results.Bytes(bytes, "image/jpeg");
    }

    private static IResult HistoryRefusal(HistoryResult result) => result switch
    {
        HistoryResult.NoId => Failure(409, "history-no-id", "Save your VATSIM ID in Settings, Plugins first."),
        HistoryResult.Running => Failure(409, "history-running", "wayPoint is already reading your VATSIM history."),
        HistoryResult.Wait => Failure(409, "history-wait", "wayPoint waits between two reads of VATSIM. Try again in a few minutes."),
        HistoryResult.Changed => Failure(409, "history-changed", "That preview is no longer current. Nothing was brought in: look again."),
        HistoryResult.Question => Failure(409, "history-question", "Your imported VATSIM history is still here. Choose what happens to it."),
        HistoryResult.BadChoice => BadRequest(),
        HistoryResult.NotRemoved => Failure(503, "history-not-removed",
            "Your VATSIM ID is saved, but the imported history couldn't be removed. Remove it in the Logbook, on Insights."),
        _ => Failure(503, "store-unavailable", "wayPoint can't save that. Nothing was changed."),
    };

    /// <summary>The pilot's VATSIM history. Nothing is read from VATSIM but on the read route.</summary>
    private static void HistoryRoutes(WebApplication app, HistoryService history)
    {
        static IResult Told((HistoryResult Result, HistoryStateView? View) answer, int status = 200) =>
            answer.Result == HistoryResult.Ok ? Results.Json(answer.View, Snapshot.Json, statusCode: status) : HistoryRefusal(answer.Result);
        app.MapGet("/api/history", async () =>
        {
            var (result, view) = await history.ViewAsync();
            return result == HistoryResult.Ok ? Results.Json(view, Snapshot.Json)
                : Failure(503, "store-unavailable", "wayPoint can't read the flight file.");
        });
        app.MapPost("/api/history/read", async () => Told(await history.ReadAsync(), 202));
        app.MapPost("/api/history/bring-in", async (HttpRequest request) =>
            await Body<BringInBody>(request) is { } body ? Told(await history.BringInAsync(body.Preview)) : BadRequest());
        app.MapPost("/api/history/drop", async () => Told(await history.DropAsync()));
        app.MapPost("/api/history/remove", async () => Told(await history.RemoveAsync()));
    }

    private static IResult BadRequest() => Failure(400, "bad-request", "wayPoint didn't understand that. Nothing was changed.");

    /// <summary>The logbook and its coaching. None of these is open while a screen is locked.</summary>
    private static void InsightsRoutes(WebApplication app, SessionWorker worker)
    {
        static IResult Told<T>((CommandResult Result, T? View) answer, string unavailable) where T : class =>
            answer.View is { } view ? Results.Json(view, Snapshot.Json)
                : answer.Result == CommandResult.StoreUnavailable ? Failure(503, "store-unavailable", unavailable)
                : Refusal(answer.Result);
        const string cantSave = "wayPoint can't save that. Nothing was changed.";
        app.MapGet("/api/insights", async () => Told(await worker.InsightsAsync(), "wayPoint can't read the flight file."));
        app.MapGet("/api/insights/approaches", async () => Told(await worker.ApproachesAsync(), "wayPoint can't read the flight file."));
        app.MapPost("/api/insights/goals", async (HttpRequest request) =>
            await Body<GoalsBody>(request) is { Goals: { } goals } body && goals.All(g => g is not null)
                ? Told(await worker.SaveGoalsAsync(goals, body.Version), cantSave) : BadRequest());
        app.MapPost("/api/insights/mutes", async (HttpRequest request) =>
            await Body<MuteBody>(request) is { ForGood: { } forGood } body
                ? Told(await worker.MuteAsync(body.Topic, forGood), cantSave) : BadRequest());
        app.MapPost("/api/insights/mutes/remove", async (HttpRequest request) =>
            await Body<UnmuteBody>(request) is { } body ? Told(await worker.UnmuteAsync(body.Topic), cantSave) : BadRequest());
    }

    /// <summary>An answer says which question it answers: the interruption as the page showed it.</summary>
    private static async Task<IResult> Answered(
        HttpRequest request, Func<ShownQuestion, Task<(CommandResult, Snapshot)>> command)
    {
        var shown = await Body<ShownQuestion>(request);
        return shown is null
            ? Failure(400, "no-question", "The answer doesn't say which question it answers.")
            : Answer(await command(shown));
    }

    internal static async Task<T?> Body<T>(HttpRequest request) where T : class
    {
        try { return request.HasJsonContentType() ? await request.ReadFromJsonAsync<T>(Snapshot.Json) : null; }
        catch (JsonException) { return null; }
    }

    private static IResult Answer((CommandResult Result, Snapshot Snapshot) answer) =>
        answer.Result == CommandResult.Ok ? Results.Json(answer.Snapshot, Snapshot.Json) : Refusal(answer.Result);

    /// <summary>202: the reading goes on after the answer. The view says where it stands.</summary>
    private static IResult ListsAnswer(ListsResult result, SessionWorker worker) => result switch
    {
        ListsResult.Ok => Results.Json(worker.ListsView, Snapshot.Json, statusCode: 202),
        ListsResult.SetupNeeded => Refusal(CommandResult.SetupNeeded),
        ListsResult.FlightOpen => Refusal(CommandResult.FlightOpen),
        ListsResult.ListsChanged => Failure(409, "lists-changed", "The list was read again. Pick the flight once more."),
        ListsResult.AirlinesChanged => Failure(409, "lists-changed", "Your airlines were read again. Pick the airline once more."),
        ListsResult.WindowOpen => Failure(409, "window-open", "The vAMSYS window is open. Close it, then press again."),
        ListsResult.Switching => Failure(409, "switch-busy", "wayPoint is still switching the airline. Nothing was changed."),
        ListsResult.Jumpseating => Refusal(CommandResult.Jumpseating),
        ListsResult.JumpseatOpen => Failure(409, "jumpseat-open", "wayPoint does not know yet what the last jumpseat did. Press Read vAMSYS again first."),
        ListsResult.NoAirport => Failure(409, "no-airport", "wayPoint must know where vAMSYS has you first. Press Read vAMSYS again."),
        _ => Failure(409, "nothing-to-show", "There is nothing to show."),
    };

    /// <summary>The press that reads again. After the flight the page reads by itself.</summary>
    private static IResult ReadAnswer(ListsResult result, WayPoint.Core.Outside.OutsideHold? held, SessionWorker worker) =>
        held is not null ? TooEarly(held)
        : result == ListsResult.FlightOpen ? Failure(409, "flight-open", "vAMSYS is read again after this flight.") : ListsAnswer(result, worker);

    /// <summary>A service that may not be asked now: nothing was opened. Whose limit it is, and how long.</summary>
    private static IResult TooEarly(WayPoint.Core.Outside.OutsideHold held) =>
        Results.Json(new { error = new { code = "too-early", message = held.Words }, waitSeconds = (int)Math.Ceiling(held.In.TotalSeconds) }, statusCode: 409);

    private static IResult Refusal(CommandResult result) => result switch
    {
        CommandResult.BadCode => Failure(400, "bad-code", "Type a four-letter airport code."),
        CommandResult.SameAirports => Failure(400, "same-airports", "From and To are the same airport. SimBrief needs two."),
        CommandResult.BadRegistration => Failure(400, "bad-registration", "Type the registration: letters, digits and a hyphen."),
        CommandResult.BadType => Failure(400, "bad-type", "Pick this aircraft's SimBrief type, or type it as 2 to 4 letters or digits."),
        CommandResult.BadCallsign => Failure(400, "bad-callsign", "Type the callsign as 2 to 7 letters and digits, or leave it empty."),
        CommandResult.BadDeparture => Failure(400, "bad-departure", "Type the departure time as hours and minutes, like 10:40."),
        CommandResult.UnknownScenario => Failure(400, "unknown-scenario", "wayPoint can't fly that scenario yet."),
        CommandResult.FlightOpen => Failure(409, "flight-open", "A flight is still open. Finish it, or end it on Fly, under More."),
        CommandResult.BookingBusy => Failure(409, "booking-busy", "wayPoint is still booking. Nothing was changed."),
        CommandResult.FilingBusy => Failure(409, "filing-busy", "wayPoint is still filing your plan. Nothing was changed."),
        CommandResult.Jumpseating => Failure(409, "jumpseating", "wayPoint is jumpseating in vAMSYS. It takes about a minute."),
        CommandResult.NoFlight => Failure(404, "no-flight", "wayPoint has no such flight."),
        CommandResult.ToolNotFound => Failure(409, "tool-not-found", "wayPoint can't find Pegasus on this PC."),
        CommandResult.ToolNotStarted => Failure(409, "tool-not-started", "wayPoint couldn't start Pegasus. Start it yourself, then press Done."),
        CommandResult.ToolHidden => Failure(409, "tool-hidden", "Pegasus's window is hidden: open it from its tray icon."),
        CommandResult.NotCompleted => Failure(409, "not-completed", "The flight is not finished."),
        CommandResult.SetupNeeded => Failure(409, "setup-needed", "Finish setup for this scenario in Settings, Plugins."),
        CommandResult.NoAsk => Failure(404, "no-ask", "wayPoint has no such ask."),
        CommandResult.AskClosed => Failure(409, "ask-closed", "That ask is already closed."),
        CommandResult.ReadRefused => Failure(409, "read-refused", "wayPoint reads SimBrief only when you ask."),
        CommandResult.NotPlanFlight => Failure(409, "not-plan-flight", "This flight has no SimBrief plan to work with."),
        CommandResult.NoFilingLink => Failure(409, "no-filing-link", "The plan has no VATSIM filing link."),
        CommandResult.NotOnlineFlight => Failure(409, "not-online-flight", "The filing is checked before the flight moves, or only for a flight on VATSIM."),
        CommandResult.NotCancellable => Failure(409, "not-cancellable",
            "This flight can't be cancelled: it has left the blocks, or wayPoint can't tell that it hasn't."),
        CommandResult.NotOpen => Failure(409, "not-open", "This flight is no longer open. Nothing was changed."),
        CommandResult.BadGoal => Failure(400, "bad-goal", "Pick one or two goals from the list. Nothing was changed."),
        CommandResult.GoalsNotYet => Failure(409, "goals-not-yet", "Goals start after 20 flights."),
        CommandResult.CoachingChanged => Failure(409, "coaching-changed",
            "Your goals have changed since this page showed them. Nothing was saved: check them and try again."),
        CommandResult.BadTopic => Failure(400, "bad-topic", "wayPoint doesn't know that note. Nothing was changed."),
        CommandResult.ClosingOver => Failure(409, "closing-over", "That countdown is over. Nothing was changed."),
        CommandResult.ReportOpen => Failure(409, "report-open", "The Pegasus report was not seen as sent. Nothing was changed."),
        CommandResult.ReportYours => Failure(409, "report-yours", "wayPoint can't press it now. Send it in Pegasus."),
        CommandResult.PegasusOver => Failure(409, "pegasus-over", "That countdown is over. Look in Pegasus."),
        CommandResult.AwayOver => Failure(409, "away-over", "That no longer applies. Look at the flight page."),
        CommandResult.VPilotOver => Failure(409, "vpilot-over", "That countdown is over. Look in vPilot."),
        CommandResult.NotOnline => Failure(409, "not-online", "VATSIM doesn't show you online now."),
        CommandResult.NothingHeld => Failure(409, "nothing-held", "No app is waiting for that any more. Nothing was started."),
        CommandResult.NoticeOver => Failure(409, "notice-over", "That question is over. Nothing was started."),
        CommandResult.UnknownSite => Failure(400, "unknown-site", "wayPoint doesn't know that site."),
        CommandResult.SwitchOff => Failure(409, "switch-off", "Add it in Settings, Plugins first."),
        CommandResult.NotInterrupted => Failure(409, "not-interrupted", "This flight is no longer waiting for an answer."),
        CommandResult.QuestionChanged => Failure(409, "question-changed",
            "What this answer does has changed. Nothing was done: read it again."),
        _ => Failure(503, "store-unavailable", "wayPoint can't save the flight. Nothing was changed."),
    };

    private static IResult Failure(int status, string code, string message) =>
        Results.Json(new { error = new { code, message } }, statusCode: status);

    internal static IResult Refused(int status, string code, string message) => Failure(status, code, message);

    internal static Task Error(HttpContext context, int status, string code, string message) =>
        Failure(status, code, message).ExecuteAsync(context);

    private static async Task Socket(HttpContext context, SnapshotHub hub, PinLock pin, Where where, TimeSpan interval, CancellationToken stopping)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = 400;
            return;
        }
        var token = LockRoutes.TokenOf(context);
        using var socket = await context.WebSockets.AcceptWebSocketAsync(
            context.WebSockets.WebSocketRequestedProtocols.Contains("waypoint") ? "waypoint" : null);
        using var gone = CancellationTokenSource.CreateLinkedTokenSource(stopping, context.RequestAborted);
        // A phone is never the PC's window, whatever User-Agent it sends: it is a screen somebody is watching.
        var updates = hub.Subscribe(window: where == Where.Pc && context.Request.Headers.UserAgent.ToString() == DesktopWindow.UserAgent,
            device: where == Where.Device);
        bool Allowed() => where == Where.Device ? pin.AllowsDevice(token) : pin.Allows(token);
        // Client messages are ignored; reading them is how a closed socket is noticed.
        var receive = Task.Run(async () =>
        {
            var buffer = new byte[1024];
            try
            {
                while (socket.State == WebSocketState.Open
                       && (await socket.ReceiveAsync(buffer.AsMemory(), gone.Token)).MessageType != WebSocketMessageType.Close) { }
            }
            catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
            finally { await gone.CancelAsync(); }
        });
        try
        {
            var latest = hub.Latest;
            var told = false;
            while (!gone.IsCancellationRequested)
            {
                if (updates.Reader.TryRead(out var newer)) latest = newer;
                // Checked before every send: a lock is heard within one turn of this loop, and nothing more goes out after it.
                if (!Allowed())
                {
                    await socket.SendAsync("""{"lock":{"locked":true,"pinSet":true}}"""u8.ToArray(), WebSocketMessageType.Text, true, gone.Token);
                    // CloseOutputAsync, then let the receive loop see the client's close: CloseAsync would collide with
                    // the pending receive, and cancelling at once aborts the connection before the page can read the code.
                    await socket.CloseOutputAsync((WebSocketCloseStatus)4401, "locked", gone.Token);
                    await Task.WhenAny(receive, Task.Delay(TimeSpan.FromSeconds(2), CancellationToken.None));
                    return;
                }
                var set = pin.PinSet;
                if (set != told)
                {
                    var text = "{\"lock\":{\"locked\":false,\"pinSet\":" + (set ? "true" : "false") + "}}";
                    await socket.SendAsync(System.Text.Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, gone.Token);
                    told = set;
                    continue;
                }
                await socket.SendAsync(SnapshotHub.Bytes(latest), WebSocketMessageType.Text, true, gone.Token);
                await Task.Delay(interval, gone.Token);
                using var second = CancellationTokenSource.CreateLinkedTokenSource(gone.Token);
                second.CancelAfter(TimeSpan.FromSeconds(1) - interval > TimeSpan.Zero ? TimeSpan.FromSeconds(1) - interval : TimeSpan.Zero);
                try { await updates.Reader.WaitToReadAsync(second.Token); }
                catch (OperationCanceledException) when (!gone.IsCancellationRequested) { }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException) { }
        finally
        {
            hub.Unsubscribe(updates);
            await gone.CancelAsync();
            await receive;
        }
    }
}
