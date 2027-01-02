using System.IO.Compression;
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
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WayPoint.Core;
using WayPoint.Core.Airports;
using WayPoint.Core.Apps;
using WayPoint.Core.Insights;
using WayPoint.Core.Lock;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Session;
using static WayPoint.App.CommandAnswers;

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

        /// <summary>The cards the app in the sim asks for; none in a test that leaves it out.</summary>
        public SimCards? Cards { get; init; }

        /// <summary>"Send a test" of the notifications. It gives nothing while there is nobody to send one.</summary>
        public Func<Task<NotifyTested?>?>? NotifyTest { get; init; }
        /// <summary>Whether Windows' own settings show wayPoint's notifications; null is "can't tell".</summary>
        public Func<bool?>? WindowsShows { get; init; }

        /// <summary>What a report to GitHub is made of; none in a test that leaves it out.</summary>
        public ReportSource? Report { get; init; }

        /// <summary>The plugins this wayPoint was built with; none in a test that leaves it out.</summary>
        public WayPoint.Core.Plugins.PluginRegistry? Plugins { get; init; }

        /// <summary>Where a plugin's path that is not used is written down, that a name was set, and a route that failed; none in a test that leaves it out.</summary>
        public Action<string>? Log { get; init; }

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
        builder.Services.AddResponseCompression(o => o.Providers.Add<GzipCompressionProvider>());
        builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
        // For the names a refusal says. A listener that is only tried has none.
        if (parts.Worker is { } worker) builder.Services.AddSingleton(worker);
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
    private static void TabletFiles(WebApplication app, Where where, string folder, SimCards? cards)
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
        PcOnlyRoute(app.MapGet("/tablet/cards", (HttpContext context) => CardRoute.Answer(context, cards))
            .WithMetadata(new OpenWhileLocked()), "The tablet in the sim is on the PC.");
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

    private static readonly string[] KnownMethods = ["GET", "HEAD", "POST", "PUT", "PATCH", "DELETE", "OPTIONS"];

    /// <summary>
    /// What the log says of a route that failed. The exception's message, the path as it was sent, the query, the headers
    /// and the body can hold the pilot's data or a key: none of them is in it.
    /// </summary>
    private static string FailedLine(HttpContext context, Exception e)
    {
        var type = e.GetType().Name;
        if (e is BadHttpRequestException refused) return $"Route failed: {type} {refused.StatusCode}.";
        // The method is the sender's own word, so only a known one is written.
        var method = KnownMethods.Contains(context.Request.Method) ? context.Request.Method : "other";
        var pattern = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "no route";
        return $"Route failed: {method} {pattern}: {type} in {MethodOf(e)}.";
    }

    /// <summary>The page gave the request up, or its connection went: nothing of wayPoint's failed. A cancel while the request still stands is a fault.</summary>
    private static bool GivenUp(HttpContext context, Exception e) =>
        context.RequestAborted.IsCancellationRequested && e is (OperationCanceledException or BadHttpRequestException or Microsoft.AspNetCore.Connections.ConnectionResetException);

    /// <summary>Where it was thrown. An async method and a lambda are named by the method they were written in.</summary>
    private static string MethodOf(Exception e)
    {
        if (e.TargetSite is not { } thrower) return "unknown";
        var name = thrower.Name == "MoveNext" ? thrower.DeclaringType?.Name ?? thrower.Name : thrower.Name;
        return Regex.Match(name, "<([^<>]+)>") is { Success: true } written ? written.Groups[1].Value : name;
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
                if (!GivenUp(context, e)) parts.Log?.Invoke(FailedLine(context, e));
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

        TabletFiles(app, where, Path.GetFullPath(Path.Combine(webRoot, "tablet")), parts.Cards);

        // The logbook's answer grows with every flight, and a phone reads it over the air. The page of an answer grows
        // with its range. They hold nothing secret, and no other answer is packed.
        app.UseWhen(c => c.Request.Path == "/api/insights" || (c.Request.Path.StartsWithSegments("/api/insights/answer") && c.Request.Query.ContainsKey("range")), packed => packed.UseResponseCompression());

        // Everything from here on is behind the gate: it refuses by default, and only marked endpoints are open.
        LockRoutes.Gate(app, pin, where);
        LockRoutes.Map(app, pin, () => hub.Latest.Wallpaper, where);
        app.MapGet("/api/state", () => Results.Json(hub.Latest, Snapshot.Json));
        // Airports: up to eight for what was typed, and the names of the codes the page shows. Only reads.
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
            Told(await worker.DoneAsync(id, (await Body<FinishBody>(request))?.Without == true), parts.Plugins?.Find(worker.TrackedBy ?? "")?.Called));
        app.MapPost("/api/flights/{id}/next", async (string id, HttpRequest request) =>
            Answer(await worker.FlyOnAsync(id, (await Body<NextBody>(request))?.Disconnect == true)));
        app.MapPost("/api/flights/{id}/cancel", async (string id) => Answer(await worker.CancelAsync(id)));
        app.MapPost("/api/flights/{id}/go-on", async (string id) => Answer(await worker.GoOnWithOldAsync(id)));
        app.MapPost("/api/flights/{id}/tonight", async (string id) => Answer(await worker.StopForTonightAsync(id)));
        // "Send it" records the answer and brings the tracker's window: nothing is pressed in it.
        app.MapPost("/api/flights/{id}/end-question/send", async (string id) => Told(await worker.SendItAsync(id), parts.Plugins?.Find(worker.TrackedBy ?? "")?.Called)).WithMetadata(new OpensWindow());
        app.MapPost("/api/flights/{id}/end-question/no-report", async (string id) => Answer(await worker.NoReportAsync(id)));
        app.MapPost("/api/flights/{id}/end-question/later", async (string id) => Answer(await worker.EndLaterAsync(id)));
        app.MapPost("/api/flights/{id}/end-question/disconnect", async (string id) => Answer(await worker.DisconnectAtEndAsync(id)));
        // Words and counts only. What is left out of the body is as wayPoint saw it.
        app.MapPost("/api/flights/{id}/end-correction", async (string id, HttpRequest request) =>
            await Body<EndTypedBody>(request) is { } typed && Named<EndAs>(typed.End, out var end) && Named<ReportIs>(typed.Report, out var report) && report is null or ReportIs.Sent or ReportIs.None
                ? Answer(await worker.CorrectEndAsync(id, new(end, typed.Airport, report))) : Refusal(CommandResult.UnknownChoice));
        app.MapPost("/api/flights/{id}/end-correction/undo", async (string id) => Answer(await worker.CorrectEndAsync(id, null)));
        app.MapPost("/api/flights/{id}/end-now", async (string id) => Answer(await worker.EndAsync(id)));
        app.MapGet("/api/flights/{id}/debrief", async (string id) =>
        {
            var (result, debrief) = await worker.DebriefAsync(id);
            if (debrief is not null) return Results.Json(debrief, Snapshot.Json);
            return result == CommandResult.StoreUnavailable
                ? Failure(503, "store-unavailable", Words.FlightFileUnread)
                : Refusal(result);
        });
        app.MapPost("/api/flights/{id}/plan/open", async (string id, HttpRequest request) =>
            Answer(await worker.OpenPlanPageAsync(id, (await Body<PlanOpenBody>(request))?.Book == true))).WithMetadata(new OpensWindow());
        app.MapGet("/api/events", async (HttpContext c) => parts.Events is { } events
            ? Results.Json(await events.ViewAsync(), WayPoint.Core.Session.Snapshot.Json) : Results.NoContent());
        app.MapPost("/api/events/read", async (HttpContext c) =>
        {
            if (parts.Events is not { } events) return Results.NoContent();
            if (await worker.AtWorkAsync() is var busy and not CommandResult.Ok) return Refusal(busy);
            var (read, held) = await events.ReadNetworkAsync();
            return read ? Results.Json(await events.ViewAsync(), Snapshot.Json)
                : held is not null ? TooEarly(held) : Failure(409, "events-not-read", events.NotRead);
        });
        // The body says only whether it was pressed: the airline is the one in the settings.
        app.MapPost("/api/airline/events/read", async (ReadListsBody? body) => await worker.ReadEventsAsync(body?.Again == true) switch
        {
            (ListsResult.Ok or ListsResult.NotInUse, _) => Results.Json(worker.EventsView, Snapshot.Json, statusCode: 202),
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
        app.MapPost("/api/airline/open", async () => Answer(await worker.OpenAirlineAsync(parts.Opening is { } pc ? pc.Early : null))).WithMetadata(new OpensWindow());
        // What was found before a flight of the airline. No answer here books, changes or cancels anything.
        app.MapPost("/api/found/look", async () => Answer(await worker.LookAgainAsync())).WithMetadata(new OpensWindow());
        // wayPoint's page is in front again after "Open bookings" opened the pilot's own browser.
        app.MapPost("/api/found/back", async () => Answer(await worker.LookAgainAsync(back: true))).WithMetadata(new OpensWindow());
        app.MapPost("/api/found/fly", async (HttpRequest request) =>
            await Body<FlyBookingBody>(request) is { } said ? Answer(await worker.FlyBookingAsync(said.Scenario, said.Plan, said.From, said.To)) : BadRequest()).WithMetadata(new OpensWindow());
        app.MapPost("/api/found/not-its-plan", async (HttpRequest request) =>
            await Body<NotItsPlanBody>(request) is { Plan: { } plan } ? Answer(await worker.NotItsPlanAsync(plan)) : BadRequest());
        app.MapPost("/api/found/other", async () => Answer(await worker.AnotherFlightAsync()));
        app.MapPost("/api/found/go-on", async () => Answer(await worker.GoOnAsync())).WithMetadata(new OpensWindow());
        app.MapPost("/api/found/sign-in", async () => Answer(await worker.SignInForLookAsync())).WithMetadata(new OpensWindow());
        app.MapPost("/api/found/leave", async () => Answer(await worker.LeaveLookAsync()));
        app.MapPost("/api/airline/notices", async () => ListsAnswer(await worker.ShowNoticesAsync(), worker)).WithMetadata(new OpensWindow());
        app.MapPost("/api/airline/choose", async () => ListsAnswer(await worker.ChooseAirlineAsync(), worker)).WithMetadata(new OpensWindow());
        // An id as the choice page gives it, and the name it was shown with: anything else is refused before a window opens.
        app.MapPost("/api/airline/switch", async (HttpRequest request) =>
            await Body<SwitchBody>(request) is not { Id: { } id, Name: { Length: > 0 } name } || !WayPoint.Core.Plugins.Contracts.AirlineCard.IsId(id)
                ? Refusal(CommandResult.BadCode) : ListsAnswer(await worker.SwitchAirlineAsync(id, name), worker)).WithMetadata(new OpensWindow());
        // Four letters and nothing else, before anything is opened. NotThrough: the pilot looked, and the last one did nothing.
        app.MapPost("/api/airline/jumpseat", async (HttpRequest request) =>
            await Body<JumpseatBody>(request) is not { Icao: { } icao } body || !WayPoint.Core.Aircraft.KnownAirports.IsCode(icao) ? Refusal(CommandResult.BadCode)
                : ListsAnswer(await worker.JumpseatAsync(icao, body.NotThrough == true), worker)).WithMetadata(new OpensWindow());
        app.MapPost("/api/flights/{id}/booking/retry", async (string id) => Answer(await worker.RetryBookingAsync(id))).WithMetadata(new OpensWindow());
        // The time of the press as the page was given it. Nothing is opened: the next press on the ask looks first.
        app.MapPost("/api/flights/{id}/booking/none", async (string id, HttpRequest request) =>
            await Body<NoBookingBody>(request) is { } said ? Answer(await worker.NoBookingThereAsync(id, said.Press)) : BadRequest());
        app.MapPost("/api/flights/{id}/booking/again", async (string id) => Answer(await worker.BookAgainAsync(id))).WithMetadata(new OpensWindow());
        app.MapPost("/api/flights/{id}/booking/fly", async (string id, HttpRequest request) =>
            await Body<ShownBookingBody>(request) is { } shown ? Answer(await worker.FlyChangedAsync(id, shown.From, shown.To)) : BadRequest()).WithMetadata(new OpensWindow());
        // Only the PC's own page comes back from a page that was opened on the PC.
        PcOnlyRoute(app.MapPost("/api/flights/{id}/booking/back", async (string id) => Answer(await worker.CameBackAsync(id))).WithMetadata(new OpensWindow()), "wayPoint looks for it on the PC.");
        app.MapPost("/api/flights/{id}/booking/without", async (string id) => Answer(await worker.GoOnUnbookedAsync(id)));
        app.MapPost("/api/flights/{id}/filing/open", async (string id, HttpRequest request) =>
            Answer(await worker.OpenFilingAsync(id, (await Body<FilingOpenBody>(request))?.Site == true))).WithMetadata(new OpensWindow());
        app.MapPost("/api/flights/{id}/filing/again", async (string id) => Answer(await worker.FileAgainAsync(id))).WithMetadata(new OpensWindow());
        app.MapPost("/api/flights/{id}/filing/without", async (string id) => Answer(await worker.GoOnUnfiledAsync(id)));
        app.MapPost("/api/flights/{id}/filing/read", async (string id) =>
        {
            var (result, snapshot) = await worker.CheckFilingAsync(id);
            return result == CommandResult.Ok ? Results.Json(snapshot, Snapshot.Json, statusCode: 202) : Refusal(result);
        });
        app.MapPost("/api/flights/{id}/plan/browser", async (string id) => Answer(await worker.UseBrowserAsync(id))).WithMetadata(new OpensWindow());
        app.MapPost("/api/flights/{id}/plan/read", async (string id, HttpRequest request) =>
            (await Body<ReadBody>(request))?.Reason switch
            {
                "made" when worker.PlanHeld is { } held && await worker.SaidBookedAsync(id) => TooEarly(held),
                "made" => Answer(await worker.PlanReadAsync(id, ReadReason.MadeThePlan)),
                _ => Refusal(CommandResult.ReadRefused),
            });
        app.MapPost("/api/flights/{id}/plan/use", async (string id, HttpRequest request) =>
            Answer(await worker.UseOfferedPlanAsync(id, (await Body<UsePlanBody>(request))?.RequestId)));
        // The press on Fly that looks for a plan: one press, one read.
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
        PcOnlyRoute(app.MapPost("/api/hand", async () => Answer(await worker.TakeHandAsync())), "Take over on the PC.");
        app.MapPost("/api/closing/keep", async (HttpRequest request) =>
            (await Body<KeepBody>(request))?.Round is { } round
                ? Answer(await worker.KeepToolsOpenAsync(round)) : Refusal(CommandResult.ClosingOver));
        app.MapPost("/api/closing/now", async (HttpRequest request) =>
            (await Body<KeepBody>(request))?.Round is { } round
                ? Answer(await worker.CloseToolsNowAsync(round)) : Refusal(CommandResult.ClosingOver));
        app.MapPost("/api/flights/{id}/away/{press}", async (string id, string press) =>
            press.All(char.IsAsciiLetterLower) && Enum.TryParse<AwayPress>(press, true, out var named)
                ? Answer(await worker.AwayAsync(id, named)) : Refusal(CommandResult.AwayOver));
        app.MapPost("/api/flights/{id}/emergency/{turn}", async (string id, string turn) => turn is "on" or "off"
            ? Answer(await worker.EmergencyAsync(id, turn == "on")) : Refusal(CommandResult.NoEmergency));
        // The airport and the time of the question that was seen: an answer to another one is refused.
        app.MapPost("/api/flights/{id}/going/{press}", async (string id, string press, HttpRequest request) =>
            press.All(char.IsAsciiLetterLower) && Enum.TryParse<GoingPress>(press, true, out var named) && await Body<GoingBody>(request) is { } said
                ? Answer(await worker.GoingAsync(id, named, said.Airport, said.At)) : Refusal(CommandResult.GoingOver));
        app.MapPost("/api/flights/{id}/hung/{press}", async (string id, string press, HttpRequest request) =>
            press.All(char.IsAsciiLetterLower) && Enum.TryParse<HungPress>(press, true, out var named) && await Body<HungBody>(request) is { } said
                ? Answer(await worker.HungAsync(id, named, said.Since)) : Refusal(CommandResult.NotInterrupted));
        app.MapPost("/api/flights/{id}/messages/clear", async (string id) => Answer(await worker.ClearMessagesAsync(id)));
        app.MapPost("/api/flights/{id}/network/track", async (string id) => Answer(await worker.TrackAsync(id))).WithMetadata(new OpensWindow());
        InsightsRoutes(app, worker);
        PageFaults.Map(app, parts.Log);
        app.MapPost("/api/sessions/check", async () => Answer(await worker.CheckSessionsAsync()));
        // By the key of a declared site: the address is never the caller's.
        app.MapPost("/api/sessions/{site}/sign-in", async (string site) =>
            parts.Plugins?.SignedInByPress(site) is not { } plugin
                ? parts.Plugins is { } some && PluginRoutes.AnyRefused(some) ? PluginRoutes.OfARefusedOne() : Refusal(CommandResult.UnknownSite)
                : !plugin.Usable ? Failure(409, "not-in-use", plugin.NotUsed!) : Answer(await worker.SignInAsync(site))).WithMetadata(new OpensWindow());
        if (setup is not null) SetupRoutes(app, parts, setup);
        if (history is not null) HistoryRoutes.Map(app, history);
        if (apps is not null) AppRoutes(app, apps, worker, hub, setup);
        if (parts.Phone is { } phone) PhoneRoutes.Map(app, phone, pin, where);
        if (parts.Reset is { } reset) ResetRoutes(app, reset);
        if (parts.Updates is { } updates) UpdateRoutes(app, updates.Updater, updates.Exit, hub);
        if (parts.Report is { } report) ReportRoutes.Map(app, report, hub, setup?.Programs ?? WayPoint.Core.Setup.ProgramList.SimOnly);
        string NotSaved() => setup?.NotSaved ?? Words.SetupNotSaved;
        if (parts.Backups is { } backups) BackupRoutes.Map(app, backups, NotSaved);
        if (parts.Tablet is { } tablet) TabletRoutes.Map(app, tablet, NotSaved);
        if (parts.Opening is { } opening) OpenRoutes.Map(app, opening, hub, setup, parts.Events, parts.Plugins);
        app.Map("/ws", context => Socket(context, hub, pin, where, broadcastInterval, app.Lifetime.ApplicationStopping));
        if (parts.Plugins is not { } plugins) return;
        var routes = SetupAnswers.Routes(parts);
        PluginRoutes.Map(app, plugins, setup is null ? null : new PluginFacts(setup, () => hub.Latest.Sessions, plugins, routes), parts.Own, parts, routes);
        // Last: a path wayPoint has itself is never a plugin's.
        PluginRoutes.MapDeclared(app, plugins, routes, parts.Log);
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
                ResetService.Result.FlightOpen => Failure(409, "flight-open", reset.Reason),
                ResetService.Result.WordMissing => Failure(400, "word-missing", $"Type {ResetService.EraseWord} to erase everything. Nothing was changed."),
                ResetService.Result.CopyClosed => Failure(409, "copy-closed", "No place was chosen for the copy. Nothing was reset."),
                _ => Failure(503, "copy-failed", "The copy was not saved there. Nothing was reset. Choose another place."),
            };
        }).WithMetadata(new OpensWindow()), OnThePc);
    }

    /// <summary>Check now, Later, and Update and restart: only on the PC; the last never during a flight. Each answers with what the updater says.</summary>
    private static void UpdateRoutes(WebApplication app, WayPoint.Core.Updates.Updater updater, Action exit, SnapshotHub hub)
    {
        const string OnThePc = "wayPoint is updated on the PC.";
        IResult Now(int status = 200) => Results.Json(updater.View, Snapshot.Json, statusCode: status);
        PcOnlyRoute(app.MapPost("/api/update/check", async (CancellationToken ct) => await updater.CheckAsync(ct) is { } held ? TooEarly(held) : Now()), OnThePc);
        PcOnlyRoute(app.MapPost("/api/update/later", () => { updater.Later(); return Now(); }), OnThePc);
        PcOnlyRoute(app.MapPost("/api/update/install", () => updater.Install(exit) switch
        {
            WayPoint.Core.Updates.Updater.Result.Started => Now(202),
            WayPoint.Core.Updates.Updater.Result.FlightOpen => Failure(409, "flight-open", hub.Latest.WaitsFor(WayPoint.Core.Updates.Updater.FlightOpenReason) ?? WayPoint.Core.Updates.Updater.FlightOpenReason),
            _ => Failure(409, "nothing-ready", WayPoint.Core.Updates.Updater.NothingReadyReason),
        }), OnThePc);
    }

    private sealed record ReadBody(string? Reason);
    private sealed record UsePlanBody(string? RequestId);
    private sealed record NoBookingBody(DateTimeOffset? Press);
    /// <param name="Plan">With "Use this plan": the plan that was shown.</param>
    private sealed record FlyBookingBody(string? Scenario, string? Plan, string? From, string? To);
    /// <summary>The airports of the booking as they were shown; null where they were not.</summary>
    private sealed record ShownBookingBody(string? From, string? To);
    private sealed record NotItsPlanBody(string? Plan);
    private sealed record FilingOpenBody(bool? Site);
    private sealed record PlanOpenBody(bool? Book);
    private sealed record ReadListsBody(bool? Again);
    private sealed record JumpseatBody(string? Icao, bool? NotThrough);
    private sealed record SwitchBody(string? Id, string? Name);
    private sealed record FleetBody(string? To, string? Callsign, string? Departs, string? Version);
    private sealed record GoalsBody(GoalChoice[]? Goals, string? Version);
    private sealed record MuteBody(string? Topic, bool? ForGood);
    private sealed record UnmuteBody(string? Topic);
    internal sealed record KeepBody(int? Round);
    internal sealed record GoingBody(string? Airport, DateTimeOffset? At);
    private sealed record EndTypedBody(string? End, string? Airport, string? Report);
    /// <summary>False for a word that is none of them. Nothing said is null.</summary>
    private static bool Named<T>(string? word, out T? named) where T : struct, Enum
    {
        named = Enum.TryParse<T>(word, true, out var value) && word!.All(char.IsAsciiLetterLower) ? value : null;
        return word is null || named is not null;
    }
    internal sealed record HungBody(DateTimeOffset? Since);
    private sealed record NextBody(bool? Disconnect);
    /// <param name="Without">"Finish without it": the report was not seen as sent.</param>
    private sealed record FinishBody(bool? Without);
    private sealed record ScenariosBody(string[]? Scenarios, string? Version);
    private sealed record ToolsBody(string[]? Ticked, string? Version);
    internal sealed record SkipBody(string? Version);
    internal sealed record ValueBody(string? Value, string? Version);
    private sealed record DoneBody(bool? Later, string? Version);
    private sealed record ClosingBody(bool? On, string? Version);
    private sealed record ClosingToolBody(string? Id, bool? Close, string? Version);
    internal sealed record WindowBody(bool? On, string? Version);
    private sealed record OwnWindowBody(bool? On, bool? KeepAwake, bool? CloseToTray, string? Version, bool? StartWithWindows = null);
    private sealed record NameBody(string? Name, string? Version);
    private sealed record StartingBody(bool? On, string? Version);
    private sealed record StartingToolBody(string? Id, bool? Start, string? Version);
    private sealed record WallpaperBody(string? Picture, int? Strength, string? Tint, bool? PlainInFlight, bool? ShowAircraft, string? Version,
        int? PanelOpacity = null, bool? ShowTips = null, bool? ReduceMotion = null);
    private sealed record RemoveWallpaperBody(string? Id, string? Version);

    private static AskId? AskNamed(string ask) =>
        Enum.GetValues<AskId>().Where(a => AskIds.Shown(a) == ask).Select(a => (AskId?)a).FirstOrDefault();

    /// <summary>A route only a page on this PC may use: it changes which programs wayPoint starts.</summary>
    internal sealed class PcOnly;

    /// <summary>The PC's own listener, and a loopback address on it. A page on the PC that opens the home-network address is a device.</summary>
    internal static bool FromThisPc(HttpContext context) =>
        WhereOf(context) == Where.Pc && context.Connection.RemoteIpAddress is { } from && IPAddress.IsLoopback(from);

    /// <summary>wayPoint's own window on this PC. The sim's tablet and a browser come from this PC too, and are not it.</summary>
    private static bool FromOwnWindow(HttpContext context) =>
        FromThisPc(context) && context.Request.Headers.UserAgent.ToString() == DesktopWindow.UserAgent;

    private const string AppsOnThePc = "Changes to your apps are made on the PC.";

    internal static ValueTask<object?> OnThisPc(EndpointFilterInvocationContext context, EndpointFilterDelegate next) =>
        OnThisPc(AppsOnThePc)(context, next);

    private static Func<EndpointFilterInvocationContext, EndpointFilterDelegate, ValueTask<object?>> OnThisPc(string message) =>
        async (context, next) => FromThisPc(context.HttpContext) ? await next(context) : Failure(403, "pc-only", message);

    internal static void PcOnlyRoute(RouteHandlerBuilder route, string message = AppsOnThePc) =>
        route.WithMetadata(new PcOnly()).AddEndpointFilter(async (context, next) => await OnThisPc(message)(context, next));

    /// <summary>The setup view for one connection: what it may change depends on where it is.</summary>
    internal sealed class SetupAnswer(SetupService setup, AppsService? apps, bool look = false) : IResult
    {
        public Task ExecuteAsync(HttpContext context)
        {
            var view = look ? setup.Look() : setup.View();
            if (apps is not null)
            {
                var found = apps.View(FromThisPc(context));
                view = view with { Apps = found, Flows = setup.Flows(apps.Facts(found)) };
            }
            var answer = JsonSerializer.SerializeToNode(view, Snapshot.Json)!.AsObject();
            // Personal: any other page gets not even the field.
            if (!FromOwnWindow(context)) answer.Remove("callMe");
            return Results.Json(answer, Snapshot.Json).ExecuteAsync(context);
        }
    }

    private sealed record ScanBody(string? Version);
    private sealed record SwapBody(string? To, string? Version);
    /// <param name="Up">Towards the first; null is refused.</param>
    private sealed record MoveBody(string? Scenario, string? Id, bool? Up, string? Version);
    /// <param name="Forget">Forget the app; nothing else may be asked with it.</param>
    private sealed record AppBody(string? Id, bool? On, AppMoment? Moment, bool? Close, string? Options, string? Version, bool? Forget = null);
    private sealed record ProjectBody(string? Id, string? Project, string? Version);
    private sealed record NoticeBody(bool? Start);
    private sealed record LaterBody(string? Scenario);
    private sealed record LeaveBody(string? Id);

    private static IResult AppRefusal(AppResult result, SetupService? setup) => result switch
    {
        AppResult.UnknownApp => Failure(400, "unknown-app", "wayPoint doesn't know that app. Scan again."),
        AppResult.OwnRules => Failure(409, "own-rules", "wayPoint starts and closes this one by its own rules."),
        AppResult.NoOptions => Failure(400, "no-options", "Only an app you added has start options. Nothing was changed."),
        AppResult.BadOptions => Failure(400, "bad-options", StartOptions.Refused),
        AppResult.NoProject => Failure(400, "no-project", "Only an app you added can have a project on GitHub. Nothing was changed."),
        AppResult.BadProject => Failure(400, "bad-project", AppProject.Refused),
        AppResult.TooManyProjects => Failure(409, "too-many-projects", $"wayPoint asks about {AppProjects.Most} projects at most. Clear one first."),
        AppResult.NotAProgram => Failure(400, "not-a-program", "Choose an app's file (.exe) on this PC."),
        AppResult.FileUnreadable => Failure(503, "app-unreadable", "That app's file was not read. Nothing was changed."),
        AppResult.DialogOpen => Failure(409, "dialog-open", "The file window is already open on the PC."),
        AppResult.NoDialog => Failure(503, "no-dialog", "wayPoint can't open the file window."),
        AppResult.SetupChanged => Failure(409, "setup-changed",
            "Your setup has changed since this page showed it. Nothing was saved: check it and try again."),
        _ => Failure(503, "settings-unavailable", setup?.NotSaved ?? Words.SetupNotSaved),
    };

    private static void AppRoutes(WebApplication app, AppsService apps, SessionWorker worker, SnapshotHub hub, SetupService? setup)
    {
        PcOnlyRoute(app.MapGet("/api/apps/choices", async (string? from) =>
            from is "installed" or "running" ? Results.Json(await apps.ChoicesAsync(from), Snapshot.Json) : BadRequest()));
        PcOnlyRoute(app.MapPost("/api/apps/browse", async () =>
        {
            var (result, picked) = await apps.BrowseAsync();
            return result == AppResult.Ok ? Results.Json(new { app = picked }, Snapshot.Json) : AppRefusal(result, setup);
        }).WithMetadata(new OpensWindow()));
        PcOnlyRoute(app.MapPost("/api/apps/notices/{key}", async (string key, HttpRequest request) =>
            await Body<NoticeBody>(request) is { Start: { } start } ? Answer(await worker.AnswerAppAsync(key, start)) : BadRequest()));
        if (setup is null) return;
        // "Not now" hides a line that a phone shows too, and changes nothing else.
        app.MapPost("/api/apps/updates/later", async (HttpRequest request) =>
        {
            if (await Body<LaterBody>(request) is not { Scenario: { } scenario }) return BadRequest();
            if (!setup.Programs.Scenarios.Has(scenario)) return Refusal(CommandResult.UnknownScenario);
            apps.Updates?.Later(scenario);
            return Results.Json(hub.Latest, Snapshot.Json);
        });
        PcOnlyRoute(app.MapPost("/api/apps/updates/skip", async (HttpRequest request) =>
            await Body<LeaveBody>(request) is not { Id: { } id } ? BadRequest()
                : apps.Updates?.Skip(id) == true ? new SetupAnswer(setup, apps) : AppRefusal(AppResult.UnknownApp, setup)));
    }

    private static void SetupRoutes(WebApplication app, WebParts parts, SetupService setup)
    {
        var apps = parts.Apps;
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
                return result == AppResult.Ok ? new SetupAnswer(setup, apps) : AppRefusal(result, setup);
            }));
            PcOnlyRoute(app.MapPost("/api/setup/flows/move", async (HttpRequest request) =>
            {
                if (await Body<MoveBody>(request) is not { Scenario: { } scenario, Id: { } id, Up: { } up } body) return BadRequest();
                if (!setup.Programs.Scenarios.Has(scenario)) return Refusal(CommandResult.UnknownScenario);
                var result = await apps.MoveAsync(scenario, id, up, body.Version);
                return result == AppResult.Ok ? new SetupAnswer(setup, apps) : AppRefusal(result, setup);
            }));
            PcOnlyRoute(app.MapPost("/api/setup/flows/suggested", async (HttpRequest request) =>
            {
                if (await Body<ScanBody>(request) is not { } body) return BadRequest();
                var result = await apps.SuggestedOrderAsync(body.Version);
                return result == AppResult.Ok ? new SetupAnswer(setup, apps) : AppRefusal(result, setup);
            }));
            PcOnlyRoute(app.MapPost("/api/setup/apps/app", async (HttpRequest request) =>
            {
                if (await Body<AppBody>(request) is not { Id: { } id } body || (body.Moment is { } m && !Enum.IsDefined(m)))
                    return BadRequest();
                var change = new AppChange(body.On, body.Moment, body.Close, body.Options);
                if (body.Forget == true && change != new AppChange(null, null, null)) return BadRequest();
                var result = body.Forget == true ? await apps.ForgetAsync(id, body.Version) : await apps.ChangeAsync(id, change, body.Version);
                return result == AppResult.Ok ? new SetupAnswer(setup, apps) : AppRefusal(result, setup);
            }));
            PcOnlyRoute(app.MapPost("/api/setup/apps/project", async (HttpRequest request) =>
            {
                if (await Body<ProjectBody>(request) is not { Id: { } id, Project: { } project } body) return BadRequest();
                var result = await apps.ProjectAsync(id, project, body.Version);
                return result == AppResult.Ok ? new SetupAnswer(setup, apps) : AppRefusal(result, setup);
            }));
        }
        IResult Told(SetupResult result) => SetupAnswers.Told(setup, apps, result);
        Task<IResult> Applied(SetupResult result) => SetupAnswers.Applied(parts, setup, result);
        app.MapGet("/api/setup", IResult () => new SetupAnswer(setup, apps, look: true));
        app.MapPost("/api/setup/scenarios", async (HttpRequest request) =>
            await Body<ScenariosBody>(request) is { Scenarios: { } picked } body
                ? Told(await setup.ScenariosAsync(picked, body.Version)) : Told(SetupResult.UnknownScenario));
        app.MapPost("/api/setup/tools", async (HttpRequest request) =>
            await Body<ToolsBody>(request) is { Ticked: { } ticked } body
                ? await Applied(await setup.ToolsAsync(ticked, body.Version)) : Told(SetupResult.UnknownTool));
        app.MapPost("/api/setup/done", async (HttpRequest request) =>
            await Body<DoneBody>(request) is { Later: { } later } body
                ? Told(await setup.DoneAsync(later, body.Version)) : BadRequest());
        PcOnlyRoute(app.MapPost("/api/setup/window", async (HttpRequest request) =>
            await Body<OwnWindowBody>(request) is { } body && (body.On ?? body.KeepAwake ?? body.CloseToTray ?? body.StartWithWindows) is not null
                ? Told(await setup.WindowAsync(body.On, body.KeepAwake, body.Version, body.CloseToTray, body.StartWithWindows)) : BadRequest()), "Window settings are changed on the PC.");
        PcOnlyRoute(app.MapPost("/api/setup/app-versions", async (HttpRequest request) =>
            await Body<WindowBody>(request) is { On: { } on } body ? Told(await setup.AppVersionsAsync(on, body.Version)) : BadRequest()),
            "Whether wayPoint tells you about newer versions is changed on the PC.");
        const string NameOnThePc = "What wayPoint calls you is changed in its window on the PC.";
        PcOnlyRoute(app.MapPost("/api/setup/name", async (HttpRequest request) =>
        {
            if (!FromOwnWindow(request.HttpContext)) return Failure(403, "pc-only", NameOnThePc);
            if (await Body<NameBody>(request) is not { Name: { } name } body) return BadRequest();
            var saved = await setup.CallMeAsync(name, body.Version);
            // That it was done, never the name.
            if (saved == SetupResult.Ok) parts.Log?.Invoke(setup.Settings.CallMe is null ? "Setup: name cleared." : "Setup: name set.");
            return Told(saved);
        }), NameOnThePc);
        PcOnlyRoute(app.MapPost("/api/setup/left-off/seen", async () => Told(await setup.LeftOffSeenAsync())), "The note about your settings file is closed on the PC.");
        app.MapPost("/api/setup/charts", async (HttpRequest request) =>
            await Body<WindowBody>(request) is { On: { } on } body
                ? Told(await setup.ChartsButtonAsync(on, body.Version)) : BadRequest());
        app.MapPost("/api/setup/briefing", async (HttpRequest request) =>
            await Body<WindowBody>(request) is { On: { } figures } body
                ? Told(await setup.BriefingAsync(figures, body.Version)) : BadRequest());
        app.MapPost("/api/setup/closing", async (HttpRequest request) =>
            await Body<ClosingBody>(request) is { On: { } on } body
                ? Told(await setup.ClosingAsync(on, body.Version)) : BadRequest());
        PcOnlyRoute(app.MapPost("/api/setup/closing/administrator", async (HttpRequest request) =>
            await Body<ClosingBody>(request) is { On: { } on } body
                ? Told(await setup.CloseAdministratorsAsync(on, body.Version)) : BadRequest()), "Whether wayPoint closes apps that run as administrator is changed on the PC.");
        app.MapPost("/api/setup/closing/tool", async (HttpRequest request) =>
            await Body<ClosingToolBody>(request) is { Close: { } close } body
                ? Told(await setup.ClosingToolAsync(body.Id!, close, body.Version)) : BadRequest());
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
            await Body<NotificationsBody>(request) is { Empty: false } body ? Told(await body.SaveAsync(setup)) : BadRequest());
        // The notifications are the PC's, so their sound is too.
        PcOnlyRoute(app.MapPost("/api/setup/notifications/sound", async (HttpRequest request) =>
            await Body<WindowBody>(request) is { On: { } on } body
                ? Told(await setup.SoundAsync(on, body.Version)) : BadRequest()), "The sound of the notifications is changed on the PC.");
        NotifyRoutes.Map(app, parts, setup, Told);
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

    internal static IResult BadRequest() => Failure(400, "bad-request", Words.NotUnderstood);

    /// <summary>The logbook and its coaching. None of these is open while a screen is locked.</summary>
    private static void InsightsRoutes(WebApplication app, SessionWorker worker)
    {
        static IResult Told<T>((CommandResult Result, T? View) answer, string unavailable) where T : class =>
            answer.View is { } view ? Results.Json(view, Snapshot.Json)
                : answer.Result == CommandResult.StoreUnavailable ? Failure(503, "store-unavailable", unavailable)
                : Refusal(answer.Result);
        const string cantSave = "wayPoint can't save that. Nothing was changed.";
        app.MapGet("/api/insights", async () => Told(await worker.InsightsAsync(), Words.FlightFileUnread));
        app.MapGet("/api/insights/approaches", async (string? type, string? count, string? range) =>
            Told(await worker.ApproachesAsync(type, count, range), Words.FlightFileUnread));
        app.MapGet("/api/insights/answers", async (string? type) => Told(await worker.AnswersAsync(type), Words.FlightFileUnread));
        app.MapGet("/api/insights/answer/{id}", async (string id, string? type, string? range, string? split) =>
            Told(await worker.AnswerPageAsync(id, new(type, range, split)), Words.FlightFileUnread));
        // The one that writes: when the answer was opened, for a type of the book. Nothing else the request brings along is read.
        app.MapPost("/api/insights/answer/{id}/seen", async (string id, string? type) => Told(await worker.AnswerSeenAsync(id, type), cantSave));
        app.MapGet("/api/insights/flight/{id}", async (string id, CancellationToken gone) =>
            Told(await worker.FlightPageAsync(id, gone), Words.FlightFileUnread));
        app.MapGet("/api/insights/flight/{id}/moments", async (string id, CancellationToken gone) =>
            Told(await worker.MomentsAsync(id, gone), Words.FlightFileUnread));
        app.MapGet("/api/insights/set", async (string? q) => Told(await worker.FlightSetAsync(q), Words.FlightFileUnread));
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

    internal static IResult Answer((CommandResult Result, Snapshot Snapshot) answer) =>
        answer.Result == CommandResult.Ok ? Results.Json(answer.Snapshot, Snapshot.Json) : Refusal(answer.Result);

    /// <summary>A service that may not be asked now: nothing was opened. Whose limit it is, and how long.</summary>
    /// <remarks>Of a service whose plugin is not in use no time can be told: the page keeps its press, and it works once the plugin is back.</remarks>
    internal static IResult TooEarly(WayPoint.Core.Outside.OutsideHold held) => held.Why == WayPoint.Core.Outside.OutsideWhy.NotDeclared
        ? Failure(409, "not-in-use", held.Words)
        : Results.Json(new { error = new { code = "too-early", message = held.Words }, waitSeconds = (int)Math.Ceiling(held.In.TotalSeconds) }, statusCode: 409);

    internal static IResult Failure(int status, string code, string message) =>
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
