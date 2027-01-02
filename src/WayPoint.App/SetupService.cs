using System.Security.Cryptography;
using System.Text;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Core;
using WayPoint.Plugins;

namespace WayPoint.App;

public enum SetupResult { Ok, UnknownScenario, UnknownTool, BadIdentifier, Unavailable, SetupChanged, BadMemberId, BadAirlineSite,
    UnknownWallpaper, BadTint, NotAPicture, PictureTooLarge, BadPictureName, WallpapersFull, PictureNotRemoved, BadCeiling, BadPanel, BadValue, BadName, NotInWindows }

public sealed record SetupDetected(string Id, bool Found, string? Via);

/// <summary>The setting "Close my tools when MSFS closes": whether it is on, and a tick per found and ticked tool.</summary>
public sealed record ClosingSetup(bool On, IReadOnlyList<ClosingTick> Tools);

public sealed record ClosingTick(string Id, bool Close);

/// <summary>The setting "Start my tools and MSFS": whether it is on, and a tick per program that can be started.</summary>
public sealed record StartingSetup(bool On, IReadOnlyList<StartingTick> Tools);

public sealed record StartingTick(string Id, bool Start);

/// <summary>The setting by which wayPoint handles the tracker, and its second switch.</summary>
/// <param name="Asks">The steps whose control has no proven name, which stay asks.</param>
public sealed record TrackerSetup(bool On, bool Submit, IReadOnlyList<string> Asks);

/// <param name="On">"Connect for me".</param>
/// <param name="State">ready, nextStart, waits, leftOut, notFound, foreign or failed: where the plugin stands.</param>
/// <param name="Older">The client still runs the plugin of an earlier wayPoint, which passes no messages on.</param>
public sealed record ClientSetup(bool On, string State,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool Older = false);

/// <summary>The settings "Keep wayPoint on top", "Keep the PC awake during a flight", "Close to the tray" and "Start with Windows".</summary>
public sealed record WindowSetup(bool OnTop, bool KeepAwake, bool CloseToTray, bool StartWithWindows);

/// <summary>The setting "Tell me about newer versions of my apps", and the list wayPoint has.</summary>
/// <param name="Made">The day the list was made, in UTC; null while there is none.</param>
/// <param name="TooOld">It is too old to be used.</param>
/// <param name="Projects">GitHub is asked about at least one project the pilot named; never which.</param>
public sealed record AppVersionsSetup(bool On,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] DateOnly? Made = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool TooOld = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] bool Projects = false);

/// <summary>The setting "Wallpaper" and the pilot's own pictures, oldest first.</summary>
/// <param name="Picture">Null for none, and when it names an own picture whose files are gone.</param>
public sealed record WallpaperSetup(string? Picture, int Strength, string Tint, bool PlainInFlight, bool ShowAircraft, IReadOnlyList<string> Own,
    int PanelOpacity = 100, bool ShowTips = true, bool ReduceMotion = false);

/// <summary>The switches of the notifications, Windows' sound with them, and where they go.</summary>
public sealed record NotificationSetup(bool NeedsYou, bool Countdown, bool FlightDone, bool Updates = true,
    bool AtcAhead = true, bool AtcOnline = true, bool AtcMessages = true, [property: System.Text.Json.Serialization.JsonPropertyName(OldNames.OffNetwork)] bool OffNetwork = true, bool Away = true, bool WrongAltimeter = true,
    bool Sound = true, bool Landing = true, bool TopOfDescent = true, bool ArrivalChanged = true, bool StandReady = true, bool PilotMessages = true,
    [property: System.Text.Json.Serialization.JsonConverter(typeof(WayPoint.Core.Notifications.NotifyWhereText))] WayPoint.Core.Notifications.NotifyWhere Where = WayPoint.Core.Notifications.NotifyWhere.Automatic);

/// <summary>Which of its lines wayPoint sends to Windows too; one that is left out stays as it is.</summary>
internal sealed record NotificationsBody(bool? NeedsYou, bool? Countdown, bool? FlightDone, string? Version, bool? Updates = null,
    bool? AtcAhead = null, bool? AtcOnline = null, bool? AtcMessages = null, [property: System.Text.Json.Serialization.JsonPropertyName(OldNames.OffNetwork)] bool? OffNetwork = null, bool? Away = null, bool? WrongAltimeter = null,
    bool? Landing = null, bool? TopOfDescent = null, bool? ArrivalChanged = null, bool? StandReady = null, bool? PilotMessages = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Empty => (NeedsYou ?? Countdown ?? FlightDone ?? Updates ?? AtcAhead ?? AtcOnline ?? AtcMessages ?? OffNetwork ?? Away ?? WrongAltimeter
        ?? Landing ?? TopOfDescent ?? ArrivalChanged ?? StandReady ?? PilotMessages) is null;

    public Task<SetupResult> SaveAsync(SetupService setup) =>
        setup.NotificationsAsync(NeedsYou, Countdown, FlightDone, Version, Updates, AtcAhead, AtcOnline, AtcMessages, OffNetwork, Away, WrongAltimeter,
            Landing, TopOfDescent, ArrivalChanged, StandReady, PilotMessages);
}

/// <summary>The account of the real flight's source as the settings page shows it. The key itself never leaves the PC.</summary>
/// <param name="Left">The ceiling less what wayPoint's own ledger counts this month; null while that is not read.</param>
/// <param name="SourceLast30Days">The source's own count from the last usage read; null reads "can't tell".</param>
/// <param name="Source">The key of the source that is asked now.</param>
public sealed record RealAccountView(
    bool HasKey, string? Last4, int Ceiling, int? MonthUsed, int? Left, [property: System.Text.Json.Serialization.JsonPropertyName(ProgramNames.SourceLast30Days)] int? SourceLast30Days, DateTimeOffset? UsageReadAt, string Source);

/// <summary>What the first run and Connections are sent: the only answer that carries the identifier.</summary>
public sealed record SetupView : WayPoint.Core.Session.SetupBrief
{
    public SetupView(WayPoint.Core.Session.SetupBrief brief) : base(brief) { }
    /// <summary>Which settings these are. A page's write sends it back; it is only compared for equality.</summary>
    public required string Version { get; init; }
    /// <summary>Tells "no tool ticked" from "never chosen": both leave every tick off.</summary>
    public bool ToolsChosen { get; init; }
    public IReadOnlyList<SetupDetected> Detected { get; init; } = [];
    public bool FinishedLater { get; init; }
    public string? Identifier { get; init; }
    public PlanProof? Proof { get; init; }
    public string? ProofProblem { get; init; }
    [System.Text.Json.Serialization.JsonPropertyName(ProgramNames.MemberId)]
    public string? Member { get; init; }
    /// <summary>The saved airline address: carried by this answer only.</summary>
    public string? AirlineSite { get; init; }
    public required ClosingSetup Closing { get; init; }
    public required StartingSetup Starting { get; init; }
    [System.Text.Json.Serialization.JsonPropertyName(OldNames.Tracker)]
    public required TrackerSetup Tracker { get; init; }
    [System.Text.Json.Serialization.JsonPropertyName(OldNames.Client)]
    public required ClientSetup Client { get; init; }
    public required WindowSetup Window { get; init; }
    public required AppVersionsSetup AppVersions { get; init; }
    /// <summary>What wayPoint calls the pilot. The server takes it out of every answer that is not for wayPoint's own window.</summary>
    public string? CallMe { get; init; }
    public required WallpaperSetup Wallpaper { get; init; }
    public required NotificationSetup Notifications { get; init; }
    /// <summary>The account of the source of real flights that has a key: the key's last four, the ceiling and what is left. Null where nothing reports it.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RealAccountView? RealWorld { get; init; }
    /// <summary>What happens in each scenario's flow, in order.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<FlowLine>> Flows { get; init; } = new Dictionary<string, IReadOnlyList<FlowLine>>();
    /// <summary>The programs start in the order wayPoint suggests, not in one of the pilot's own.</summary>
    public bool SuggestedOrder { get; init; }

    /// <summary>The pilot's apps, added by the server, which knows whether the page is on this PC.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public AppsView? Apps { get; init; }
}

/// <summary>
/// Settings writes and the proof read. They run beside the session, never on its channel, so a slow answer of the planner
/// never stalls the recording.
/// </summary>
public sealed class SetupService
{
    private readonly ISettingsStore _store;
    private readonly PlanReader _reader;
    private readonly IProgramDetector _detector;
    private readonly TimeProvider _clock;
    private readonly SemaphoreSlim _writing = new(1, 1);
    /// <summary>One reference, so a view never carries old settings with a newer version.</summary>
    private volatile Held _held = Fresh(SetupSettings.Unread);
    private IReadOnlyList<DetectedTool> _detected = [];
    private string? _problem;
    /// <summary>False while there is a file that could not be read: nothing may be written over it.</summary>
    private volatile bool _loaded;

    private sealed record Held(SetupSettings Settings, string Version);

    /// <summary>A new version per save and per process: no page can hold it from before.</summary>
    private static Held Fresh(SetupSettings settings) => new(settings, Guid.NewGuid().ToString("N"));

    public SetupService(ISettingsStore store, PlanReader reader, IProgramDetector detector, TimeProvider? clock = null)
    {
        (_store, _reader, _detector, _clock) = (store, reader, detector, clock ?? TimeProvider.System);
        Detect();
        TryLoad();
    }

    /// <summary>Set by the worker: the snapshot is published again after a change.</summary>
    public Action Changed { get; set; } = () => { };

    /// <summary>Set by the worker: told of the programs whose tick a save takes away, before anyone can read the new settings.</summary>
    public Action<IReadOnlyList<string>> TicksTaken { get; set; } = _ => { };

    /// <summary>Set by the worker: told of the plugins a save has switched off, and of those that can't do without one of them.</summary>
    public Action<IReadOnlyList<string>> SwitchedOff { get; set; } = _ => { };

    /// <summary>The pilot's own pictures; without a store there are none and none can be added.</summary>
    public WallpaperStore? Wallpapers { get; init; }

    public SetupSettings Settings => _held.Settings;

    /// <summary>What is saved of this plugin.</summary>
    public PluginValues Of(string? plugin) => Programs.Of(Settings, plugin);

    /// <summary>What the plugins' gate goes by: whether the pilot has this one switched on, and null while the settings can't be read.</summary>
    public bool? SwitchedOn(PluginManifest plugin) => _loaded || plugin.Kind is PluginKind.App or PluginKind.Aircraft ? Settings.HasOn(plugin) : null;

    /// <summary>The pilot's plugins while no flight says others.</summary>
    public FlightPlugins Pilots => Programs.Scenarios.Pilots;

    /// <summary>Whether a page's version is the one held now.</summary>
    public bool IsCurrent(string? shown) => shown == _held.Version;

    /// <summary>What a page sends along with a change, to say which settings it showed.</summary>
    public string Version => _held.Version;

    /// <summary>Set once the real-world service exists (it needs the settings first): the account as last read, never blocking.</summary>
    public Func<RealAccountView>? RealWorld { get; set; }

    /// <summary>Set once the list of newer versions has its reader: the day it was made and whether it is too old, or null while there is none.</summary>
    public Func<(DateOnly Made, bool TooOld)?>? VersionList { get; set; }

    /// <summary>
    /// Whether wayPoint fetches the list of newer versions and tells of them. No while the settings can't be read: the pilot may have
    /// it off, and nothing goes out on a guess.
    /// </summary>
    public bool TellsVersions => _loaded && Settings.AppVersions;

    /// <summary>The projects the pilot named, by the app's id: read from the settings each time.</summary>
    public IReadOnlyList<(string App, WayPoint.Core.Apps.AppProject Project)> Projects =>
        [.. (Settings.Apps ?? []).Select(a => (a.Id, Project: WayPoint.Core.Apps.AppProject.Of(a, Programs.Known))).Where(a => a.Project is not null).Select(a => (a.Id, a.Project!))];

    /// <summary>Where wayPoint's companion of the client stands, as last looked. A run that installs nothing says ready.</summary>
    public CompanionState Plugin { get; set; }

    /// <summary>The protocol of the plugin attached now.</summary>
    public Func<int> PluginSpeaks { get; set; } = () => 0;

    /// <summary>False while there is a file that could not be read: the settings are not known yet.</summary>
    public bool Loaded => _loaded;

    /// <summary>The sim and the programs the plugins declared.</summary>
    public ProgramList Programs => _detector.Programs;

    public IReadOnlyDictionary<string, bool> Found => _detected.ToDictionary(d => d.Id, d => d.Found);

    /// <summary>The program's own version as last looked, for the row of its plugin; null when its file gave none.</summary>
    public string? VersionOf(string program) => _detected.FirstOrDefault(d => d.Id == program)?.Version;

    private void Detect() => _detected = _detector.Detect();

    /// <summary>The tools a setting's tick is shown for: those of the setting's list that are found and ticked.</summary>
    private IEnumerable<string> Tickable(SetupSettings s, IReadOnlyList<string> of)
    {
        var found = Found;
        return of.Where(t => found.GetValueOrDefault(t) && s.Tools.GetValueOrDefault(t));
    }

    private static bool Starts(SetupSettings s, string tool) => s.DontStart?.Contains(tool) != true;

    /// <summary>The programs Start would start; none while the setting is off.</summary>
    public IReadOnlyList<string> ToStart
    {
        get
        {
            var s = Settings;
            return s.StartTools ? Tickable(s, Programs.Startable).Where(t => Starts(s, t)).ToList() : [];
        }
    }

    private static bool Closes(SetupSettings s, string tool) => s.KeepOpen?.Contains(tool) != true;

    /// <summary>The tools to close once the sim has gone; none while the setting is off.</summary>
    public IReadOnlyList<string> ToClose
    {
        get
        {
            var s = Settings;
            return s.CloseTools ? Tickable(s, Programs.Closable).Where(t => Closes(s, t)).ToList() : [];
        }
    }

    /// <summary>
    /// The client and the tracker have no tick of their own: tools chosen before wayPoint looked for them would leave them out for good.
    /// </summary>
    private SetupSettings WithNewTools(SetupSettings s)
    {
        if (s.Tools.Count == 0) return s;
        var tools = new Dictionary<string, bool>(s.Tools);
        foreach (var tool in Programs.Clients.Concat(Programs.Trackers))
            if (!tools.ContainsKey(tool) && Found.GetValueOrDefault(tool)) tools[tool] = true;
        return tools.Count == s.Tools.Count ? s : s with { Tools = tools };
    }

    private bool TryLoad()
    {
        if (_loaded) return true;
        if (_store.Load() is not { } read) return false;
        (_held, _loaded) = (Fresh(LeftOff.Read(WithNewTools(read.WithDefaults(Programs)), Programs)), true);
        // Before a restart finds no file and starts with everything on.
        if (_store.Unsaved) _store.Save(_held.Settings);
        return true;
    }

    /// <summary>Nothing is saved until the damaged file has been copied.</summary>
    public bool Blocked => _store.Blocked;

    /// <summary>What a press is told whose setting was not saved.</summary>
    public string NotSaved => Blocked ? Words.DamagedNotCopied : Words.SetupNotSaved;

    /// <summary>"Close" at the line about a damaged settings file. It switches nothing, and no setup view shows it.</summary>
    internal Task<SetupResult> LeftOffSeenAsync() => Write(s => s with { LeftOff = null }, _ => true, unseen: true);

    /// <summary>Tries the settings file again if it could not be read yet.</summary>
    public void Reload()
    {
        if (_loaded) return;
        _writing.Wait();
        var now = false;
        try { now = TryLoad(); }
        finally { _writing.Release(); }
        if (now) Changed();
    }

    public IReadOnlyDictionary<string, IReadOnlyList<FlowLine>> Flows(AppsFacts? apps = null)
    {
        var s = Settings;
        return Programs.Scenarios.Ids.ToDictionary(id => id,
            id => FlowLines.For(Programs, id, s, Found, apps ?? AppsFacts.None with { Apps = s.Apps ?? [] }, ByHand(Programs.Scenarios.Of(id).Tracker), RealWorld?.Invoke().HasKey == true));
    }

    /// <summary>The steps in this tracker whose button is known and not pressed, which stay the pilot's.</summary>
    private IReadOnlyList<string> ByHand(string? tracker) => tracker is null ? [] : Programs.Find(tracker)?.ByHand ?? [];

    /// <summary>As the Flows switch does it: ticked, not left out, and starting on.</summary>
    internal SetupSettings StartingOn(SetupSettings s, string tool)
    {
        var found = Found;
        var dont = (s.DontStart ?? []).Where(k => k != tool).ToList();
        // With all of them off, the one pressed is the only one that starts.
        if (!s.StartTools) dont = Programs.Startable.Where(t => t != tool).ToList();
        var ticked = s.Tools;
        if (found.GetValueOrDefault(tool) && !s.Tools.GetValueOrDefault(tool))
            ticked = Ticks(s, t => t == tool || s.Tools.GetValueOrDefault(t));
        return s with { StartTools = true, DontStart = dont, Tools = ticked };
    }

    public SetupView View()
    {
        var held = _held;
        var s = held.Settings;
        var featured = s.LastScenario ?? s.Scenarios.FirstOrDefault() ?? Programs.Scenarios.Plain ?? "";
        var brief = new WayPoint.Core.Session.SetupBrief(
            s.Stored, s.Scenarios, featured, s.LastScenario is null ? null : s.LastScenarioAt,
            s.Planner is not null ? "saved" : s.PlannerSkipped ? "skipped" : "none",
            _detected.Select(d => new WayPoint.Core.Session.SetupTool(d.Id, d.Found, s.Tools.GetValueOrDefault(d.Id))).ToList())
        {
            Network = s.Member is not null ? "saved" : s.MemberSkipped ? "skipped" : "none",
            Airline = s.Airline is not null ? "saved" : s.AirlineSkipped ? "skipped" : "none",
            MakePlan = s.MakePlan, PlanInBrowser = s.PlanInBrowser, BookForMe = s.BookForMe, FileForMe = s.FileForMe, CloseAdministrators = s.CloseAdministrators, ChartsButton = s.ChartsButton, BriefFigures = s.BriefFigures,
        };
        return new SetupView(brief)
        {
            Detected = _detected.Select(d => new SetupDetected(d.Id, d.Found, d.Via)).ToList(),
            Flows = Flows(),
            SuggestedOrder = Programs.Order.IsSuggested(Settings),
            Version = held.Version, ToolsChosen = s.Tools.Count > 0, FinishedLater = s.FinishedLater, Identifier = s.Planner?.Value, Member = s.Member?.Value, AirlineSite = s.Airline?.Address, Proof = s.Proof, ProofProblem = _problem,
            Client = new(s.ConnectForMe, System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(Plugin.ToString()), PluginSpeaks() == 1),
            Window = new(s.KeepOnTop, s.KeepAwake, s.CloseToTray, s.StartWithWindows),
            AppVersions = VersionList?.Invoke() is { } list ? new(s.AppVersions, list.Made, list.TooOld, Projects.Count > 0) : new(s.AppVersions, Projects: Projects.Count > 0),
            CallMe = s.CallMe,
            Wallpaper = WallpaperOf(s),
            Notifications = NotificationsOf(s),
            RealWorld = RealWorld?.Invoke(),
            Closing = new(s.CloseTools, Tickable(s, Programs.Closable).Select(t => new ClosingTick(t, Closes(s, t))).ToList()),
            Starting = new(s.StartTools, Tickable(s, Programs.Startable).Select(t => new StartingTick(t, Starts(s, t))).ToList()),
            Tracker = new(s.HandleTracker, s.SubmitsReport, ByHand(Pilots.Tracker)),
        };
    }

    private WallpaperSetup WallpaperOf(SetupSettings s)
    {
        var chosen = WayPoint.Core.Setup.Wallpapers.Clean(s.Wallpaper);
        var own = Wallpapers?.Ids ?? [];
        var picture = chosen.Picture is { } id && (WayPoint.Core.Setup.Wallpapers.IsShipped(id) || own.Contains(id)) ? id : null;
        return new(picture, chosen.Strength, chosen.Tint, chosen.PlainInFlight, chosen.ShowAircraft, own, chosen.PanelOpacity, chosen.ShowTips, chosen.ReduceMotion);
    }

    private static NotificationSetup NotificationsOf(SetupSettings s)
    {
        var n = s.Notifications ?? new();
        return new(n.NeedsYou, n.Countdown, n.FlightDone, n.Updates, n.AtcAhead, n.AtcOnline, n.AtcMessages, n.OffNetwork, n.Away, n.WrongAltimeter, n.Sound,
            n.Landing, n.TopOfDescent, n.ArrivalChanged, n.StandReady, n.PilotMessages, n.Where);
    }

    /// <summary>Looks at the PC again, for the pages that list what was found.</summary>
    public SetupView Look()
    {
        Reload();
        Detect();
        _writing.Wait();
        try
        {
            var with = WithNewTools(_held.Settings);
            if (!ReferenceEquals(with, _held.Settings)) _held = Fresh(with);
        }
        finally { _writing.Release(); }
        Changed();
        return View();
    }

    /// <summary>A page's write is taken only if the page showed the settings that are held now.</summary>
    private Task<SetupResult> FromPage(string? shown, Func<SetupSettings, SetupSettings> change) =>
        Write(change, held => shown == held);

    /// <summary>The core's own write is made from the current settings, so no version is asked of it.</summary>
    private Task<SetupResult> FromCore(Func<SetupSettings, SetupSettings> change) => Write(change, _ => true);

    /// <summary>The list of the pilot's own aircraft profiles that are on. No setup view shows it, so a page that holds one is not out of date by it.</summary>
    internal Task<SetupResult> OwnProfilesAsync(Func<IReadOnlyList<OwnProfileOn>, IEnumerable<OwnProfileOn>> change) =>
        Write(s => s with { OwnProfiles = change(s.OwnProfiles ?? []).ToList() is { Count: > 0 } on ? on : null }, _ => true, unseen: true);

    /// <summary>
    /// Whether wayPoint uses a plugin that is no program: one of a service, an aircraft or the charts. Nothing else of it is saved or
    /// forgotten with this. Only who has one here may be switched, also one that has failed.
    /// </summary>
    public Task<SetupResult> UsePluginAsync(PluginManifest plugin, bool on, string? shown) => FromPage(shown, s =>
    {
        var off = (s.PluginsOff ?? []).Where(id => id != plugin.Id).Concat(on ? [] : [plugin.Id]).Order(StringComparer.Ordinal).ToList();
        return s with { PluginsOff = off.Count > 0 ? off : null };
    });

    /// <param name="save">How the store keeps them; as ever without one.</param>
    /// <param name="unseen">No page shows what is changed: the version stays.</param>
    private async Task<SetupResult> Write(Func<SetupSettings, SetupSettings> change, Func<string, bool> allowed, Func<SetupSettings, bool>? save = null, bool unseen = false)
    {
        await _writing.WaitAsync();
        var refused = false;
        try
        {
            if (!TryLoad()) return SetupResult.Unavailable;
            refused = !allowed(_held.Version);
            if (refused) return SetupResult.SetupChanged;
            var next = LeftOff.Changed(_held.Settings, change(_held.Settings));
            if (!(save ?? _store.Save)(next)) return SetupResult.Unavailable;
            // One that is only no longer found has no tick in the new list, and was not taken away.
            var taken = Programs.All.Where(t => _held.Settings.Tools.GetValueOrDefault(t) && next.Tools.TryGetValue(t, out var on) && !on).ToList();
            if (taken.Count > 0) TicksTaken(taken);
            var used = Programs.Plugins.Where(p => p.Off is null).ToList();
            _held = unseen ? _held with { Settings = next } : Fresh(next);
            // From here on the gate is shut for them. Told before another save can open it again.
            var off = used.Where(p => p.Off is not null).Select(p => p.Id).ToList();
            if (off.Count > 0) SwitchedOff(off);
        }
        finally
        {
            _writing.Release();
            if (refused) Changed();
        }
        Changed();
        return SetupResult.Ok;
    }

    /// <summary>The phone and tablet switch and the address it listens on. The core's own write: the PC page asks for it by route.</summary>
    public Task<SetupResult> PhoneAccessAsync(bool on, string? address) =>
        FromCore(s => s with { PhoneAccess = on, PhoneAddress = on ? address : s.PhoneAddress });

    /// <summary>A page's change to the pilot's apps or to the start order, with the same version check as any other.</summary>
    internal Task<SetupResult> AppsAsync(Func<SetupSettings, SetupSettings> change, string? shown) => FromPage(shown, change);

    /// <summary>An app's entry and its place in the start order go, from every file the store keeps. The other lists hold wayPoint's own programs alone.</summary>
    internal Task<SetupResult> ForgetAppAsync(string id, string? shown)
    {
        List<WayPoint.Core.Apps.PilotApp> gone = [];
        return Write(s =>
        {
            gone = (s.Apps ?? []).Where(a => a.Id == id).ToList();
            return s with { Apps = (s.Apps ?? []).Where(a => a.Id != id).ToList(), StartOrder = s.StartOrder?.Where(k => k != id).ToList() };
        }, held => shown == held, next => _store.SaveWithout(next, gone));
    }

    /// <summary>The pilot approved another file of an app: its path and hash are kept.</summary>
    internal Task<SetupResult> ApproveAppAsync(string id, string path, string sha256) =>
        FromCore(s => s with { Apps = (s.Apps ?? []).Select(a => a.Id == id ? a with { Path = path, Sha256 = sha256 } : a).ToList() });

    public Task<SetupResult> ScenariosAsync(IReadOnlyList<string> picked, string? shown)
    {
        if (picked.Any(p => !Programs.Scenarios.Has(p))) return Task.FromResult(SetupResult.UnknownScenario);
        return FromPage(shown, s => s with { Scenarios = picked.Distinct().ToList() });
    }

    public Task<SetupResult> ToolsAsync(IReadOnlyList<string> ticked, string? shown)
    {
        if (ticked.Any(t => !Programs.Has(t))) return Task.FromResult(SetupResult.UnknownTool);
        return FromPage(shown, s => s with
        {
            Tools = Ticks(s, ticked.Contains),
        });
    }

    /// <summary>A tick for each program that is found. One whose plugin is missing today keeps what the pilot had, and is no new one when it is back.</summary>
    private Dictionary<string, bool> Ticks(SetupSettings s, Func<string, bool> on)
    {
        var found = Found;
        return s.Tools.Where(t => !Programs.Has(t.Key)).Concat(Programs.All.Where(t => found.GetValueOrDefault(t)).Select(t => KeyValuePair.Create(t, on(t)))).ToDictionary();
    }

    /// <summary>One setting of a plugin, as its page sent it. Refused as <paramref name="bad"/> when it is not what the plugin declares.</summary>
    internal Task<SetupResult> SaveAsync(PluginManifest? plugin, PluginSetting? setting, object? value, string? shown, SetupResult bad = SetupResult.BadValue) =>
        setting is null || Settings.Of(plugin).With(setting, value) is null ? Task.FromResult(bad) : FromPage(shown, s => s.Of(plugin).With(setting, value)!);

    /// <summary>Where each plugin's secret is kept; without it none can be saved.</summary>
    internal Func<PluginManifest, ISecretSlot?>? Keys { get; set; }

    /// <summary>A secret of this plugin is saved. What it is, is told to nobody.</summary>
    internal bool HasKey(PluginManifest plugin) => Keys?.Invoke(plugin)?.Load() is not null;

    /// <summary>Saves a plugin's secret, or takes it away with null. It is in no setting and no view: the version stays.</summary>
    internal async Task<SetupResult> KeyAsync(PluginManifest plugin, PluginSetting setting, string? key, string? shown)
    {
        // The one with an ending is the real flights': it is saved and taken away by the routes that also count.
        if (setting is not { Kind: SettingKind.Secret, ShowsEnding: false } || Keys?.Invoke(plugin) is not { } slot) return SetupResult.BadValue;
        var typed = SecretKey.Parse(key);
        if (key is not null && (typed is null || !SettingCheck.Fits(plugin, setting, key))) return SetupResult.BadValue;
        await _writing.WaitAsync();
        try
        {
            if (shown != _held.Version) return SetupResult.SetupChanged;
            if (!(typed is null ? slot.Remove() : slot.Save(typed))) return SetupResult.Unavailable;
        }
        finally { _writing.Release(); }
        Changed();
        return SetupResult.Ok;
    }

    /// <summary>The plugin's switch for this use. One that stands under another does nothing without it, and keeps its value while that is off.</summary>
    internal Task<SetupResult> SwitchAsync(PluginManifest? plugin, SettingUse use, bool on, string? shown) =>
        SaveAsync(plugin, plugin?.Settings.FirstOrDefault(s => s.Use == use), on, shown);

    /// <summary>Who the pilot is at this plugin's service. Nothing is opened or read there.</summary>
    internal Task<SetupResult> AccountAsync(PluginManifest? plugin, string typed, string? shown, SetupResult bad) =>
        SaveAsync(plugin, plugin?.Settings.FirstOrDefault(s => s.Kind == SettingKind.Account), typed, shown, bad);

    /// <summary>Skip does what the page says: what was typed before it is not kept.</summary>
    internal Task<SetupResult> SkipAsync(PluginManifest? plugin, string? shown) => FromPage(shown, s => s.Of(plugin).Skip());

    /// <summary>Saves the identifier, then reads once for the proof line. A failed read keeps the identifier.</summary>
    internal async Task<SetupResult> PilotAsync(PluginManifest? planner, string typed, string? shown, ReadReason reason, CancellationToken ct)
    {
        PlannerId? Pilot(SetupSettings s) => s.Of(planner).Account is { } account ? PlannerId.Parse(account) : null;
        if (PlannerId.Parse(typed) is not { } identity || planner?.Settings.FirstOrDefault(s => s.Kind == SettingKind.Account) is not { } asked
            || Settings.Of(planner).With(asked, typed) is null) return SetupResult.BadIdentifier;
        var saved = await FromPage(shown, s => s.Of(planner).With(asked, typed)! with { Proof = Pilot(s) == identity ? s.Proof : null });
        if (saved != SetupResult.Ok) return saved;

        const string owner = "setup";
        _problem = $"Waiting for {planner.Name}.";
        // Another read is under way: this one follows it, unless a later Save has taken over by then.
        while (_reader.Claim(reason, new ReadContext(), _clock.GetUtcNow(), owner) is not Decision.Allowed)
        {
            await _reader.WhenFree().WaitAsync(ct);
            if (Pilot(_held.Settings) != identity) return SetupResult.Ok;
        }
        var read = await _reader.ReadAsync(reason, identity, owner, ct);
        // Another identifier saved meanwhile must not get this one's plan, or its error.
        if (Pilot(_held.Settings) != identity) return SetupResult.Ok;
        if (read is PlanAnswer.Got got)
        {
            var proof = new PlanProof(got.Plan.Origin.Icao, got.Plan.Destination.Icao, got.Plan.MadeAt);
            _problem = null;
            // The identifier is saved by now, so this is not a refusal: only the line is missing.
            if (await FromCore(s => Pilot(s) == identity ? s with { Proof = proof } : s) == SetupResult.Ok) return SetupResult.Ok;
            _problem = "Saved, but wayPoint can't keep the latest plan's route.";
        }
        else _problem = read.Problem(_reader.Planner);
        Changed();
        return SetupResult.Ok;
    }

    /// <summary>The pilot goes on without the planner; the proof of the name goes with it.</summary>
    internal Task<SetupResult> SkipPilotAsync(PluginManifest? planner, string? shown) => FromPage(shown, s => s.Of(planner).Skip() with { Proof = null });

    /// <summary>"Use my browser instead", in the window or on the flight: the pilot's press, which no page's version guards.</summary>
    internal Task<SetupResult> InBrowserAsync(PluginManifest? planner)
    {
        var setting = planner?.Settings.FirstOrDefault(s => s.Use == SettingUse.InBrowser);
        return setting is null ? Task.FromResult(SetupResult.BadValue) : FromCore(s => s.Of(planner).With(setting, true)!);
    }

    /// <summary>The most credits a month that wayPoint spends on real flights.</summary>
    public int CreditCeiling => Settings.CreditCeiling;

    /// <summary>A null switch stays as it is. "Start with Windows" is saved only once Windows has it.</summary>
    public async Task<SetupResult> WindowAsync(bool? onTop, bool? keepAwake, string? shown, bool? closeToTray = null, bool? startWithWindows = null)
    {
        var refused = false;
        var saved = await Write(s => s with
        {
            KeepOnTop = onTop ?? s.KeepOnTop, KeepAwake = keepAwake ?? s.KeepAwake, CloseToTray = closeToTray ?? s.CloseToTray,
            StartWithWindows = startWithWindows ?? s.StartWithWindows,
        }, held => shown == held, next =>
        {
            if (startWithWindows is not { } on) return _store.Save(next);
            refused = StartEntry?.Set(on) == false;
            if (refused) return false;
            if (_store.Save(next)) return true;
            StartEntry?.Set(Settings.StartWithWindows);
            return false;
        });
        return refused ? SetupResult.NotInWindows : saved;
    }

    /// <summary>wayPoint's entry in Windows' start list; none in a test.</summary>
    internal WindowsStartEntry? StartEntry { get; init; }

    /// <summary>At each start: the entry as the switch says, with the path this wayPoint has now. With settings that can't be read it stays as it is.</summary>
    internal void FollowStartEntry()
    {
        if (_loaded) StartEntry?.Set(Settings.StartWithWindows);
    }

    /// <summary>What wayPoint calls the pilot; an empty name clears it.</summary>
    public Task<SetupResult> CallMeAsync(string typed, string? shown) => PilotName.Parse(typed) is { } name
        ? FromPage(shown, s => s with { CallMe = PilotName.Clean(name) }) : Task.FromResult(SetupResult.BadName);

    /// <summary>A copy of the flight file after every completed flight.</summary>
    public Task<SetupResult> BackUpAsync(bool on) => FromCore(s => s with { BackUp = on });

    /// <summary>"Tell me about newer versions of my apps". Off, nothing is fetched and nothing told, from this save on.</summary>
    public Task<SetupResult> AppVersionsAsync(bool on, string? shown) => FromPage(shown, s => s with { AppVersions = on });

    /// <summary>The pilot's press on the card "In the sim's tablet"; null once a Remove is done.</summary>
    internal Task<SetupResult> SimTabletAsync(bool? on) => FromCore(s => OfThisPc(s) with { SimTablet = on });
    /// <summary>From Windows' folder window only, never from a page.</summary>
    internal Task<SetupResult> CommunityFolderAsync(string folder) => FromCore(s => OfThisPc(s) with { CommunityFolder = folder });

    /// <summary>The pilot's press on this PC. One that came with another PC's settings is none: nothing is written without a press here.</summary>
    internal bool? SimTablet => OfThisPc(Settings).SimTablet;
    internal string? CommunityFolder => OfThisPc(Settings).CommunityFolder;

    /// <summary>Tells one PC from another without naming it.</summary>
    internal static string PcMark(string name) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("wayPoint " + name.ToUpperInvariant())))[..16];
    private static readonly string ThisPc = PcMark(Environment.MachineName);

    private static SetupSettings OfThisPc(SetupSettings s) =>
        s.SimTabletPc == ThisPc ? s : s with { SimTablet = null, CommunityFolder = null, SimTabletPc = ThisPc };

    /// <summary>The briefing as lines or as figures, for every device and every later flight.</summary>
    public Task<SetupResult> BriefingAsync(bool figures, string? shown) => FromPage(shown, s => s with { BriefFigures = figures });
    public Task<SetupResult> ChartsButtonAsync(bool on, string? shown) => FromPage(shown, s => s with { ChartsButton = on });

    private static SetupSettings Wallpapered(SetupSettings s, Func<WallpaperSettings, WallpaperSettings> change) =>
        s with { Wallpaper = change(WayPoint.Core.Setup.Wallpapers.Clean(s.Wallpaper)) };

    /// <summary>A null value stays as it is; "none" clears the picture. What is out of range is refused, not clamped.</summary>
    public Task<SetupResult> WallpaperAsync(string? picture, int? strength, string? tint, bool? plainInFlight, bool? showAircraft, string? shown,
        int? panelOpacity = null, bool? showTips = null, bool? reduceMotion = null)
    {
        if (panelOpacity is { } opacity
            && (opacity < WayPoint.Core.Setup.Wallpapers.MinPanelOpacity || opacity > WayPoint.Core.Setup.Wallpapers.MaxPanelOpacity || opacity % 5 != 0))
            return Task.FromResult(SetupResult.BadPanel);
        if (strength is < 0 or > WayPoint.Core.Setup.Wallpapers.MaxStrength
            || (tint is not null && !WayPoint.Core.Setup.Wallpapers.Tints.Contains(tint)))
            return Task.FromResult(SetupResult.BadTint);
        if (picture is not (null or "none") && !WayPoint.Core.Setup.Wallpapers.IsShipped(picture) && Wallpapers?.Ids.Contains(picture) != true)
            return Task.FromResult(SetupResult.UnknownWallpaper);
        return FromPage(shown, s => Wallpapered(s, w => w with
        {
            Picture = picture is null ? w.Picture : picture == "none" ? null : picture,
            Strength = strength ?? w.Strength, Tint = tint ?? w.Tint, PlainInFlight = plainInFlight ?? w.PlainInFlight,
            ShowAircraft = showAircraft ?? w.ShowAircraft,
            PanelOpacity = panelOpacity ?? w.PanelOpacity, ShowTips = showTips ?? w.ShowTips, ReduceMotion = reduceMotion ?? w.ReduceMotion,
        }));
    }

    /// <summary>A null switch stays as it is.</summary>
    public Task<SetupResult> NotificationsAsync(bool? needsYou, bool? countdown, bool? flightDone, string? shown, bool? updates = null,
        bool? atcAhead = null, bool? atcOnline = null, bool? atcMessages = null, bool? offNetwork = null, bool? away = null, bool? wrongAltimeter = null,
        bool? landing = null, bool? topOfDescent = null, bool? arrivalChanged = null, bool? standReady = null, bool? pilotMessages = null) =>
        FromPage(shown, s =>
        {
            var n = s.Notifications ?? new();
            return s with
            {
                Notifications = n with
                {
                    NeedsYou = needsYou ?? n.NeedsYou, Countdown = countdown ?? n.Countdown, FlightDone = flightDone ?? n.FlightDone, Updates = updates ?? n.Updates,
                    AtcAhead = atcAhead ?? n.AtcAhead, AtcOnline = atcOnline ?? n.AtcOnline, AtcMessages = atcMessages ?? n.AtcMessages,
                    OffNetwork = offNetwork ?? n.OffNetwork, Away = away ?? n.Away, WrongAltimeter = wrongAltimeter ?? n.WrongAltimeter,
                    Landing = landing ?? n.Landing, TopOfDescent = topOfDescent ?? n.TopOfDescent,
                    ArrivalChanged = arrivalChanged ?? n.ArrivalChanged, StandReady = standReady ?? n.StandReady, PilotMessages = pilotMessages ?? n.PilotMessages,
                },
            };
        });

    /// <summary>Windows' sound with the notifications.</summary>
    public Task<SetupResult> SoundAsync(bool on, string? shown) => FromPage(shown, s => s with { Notifications = (s.Notifications ?? new()) with { Sound = on } });

    /// <summary>Where the notifications go.</summary>
    public Task<SetupResult> NotifyWhereAsync(WayPoint.Core.Notifications.NotifyWhere where, string? shown) =>
        FromPage(shown, s => s with { Notifications = (s.Notifications ?? new()) with { Where = where } });

    /// <summary>All or nothing: the files and the choice of them, or neither.</summary>
    public async Task<SetupResult> AddWallpaperAsync(byte[] picture, byte[] thumb)
    {
        if (Wallpapers is not { } store) return SetupResult.Unavailable;
        var (added, id) = store.Add(picture, thumb);
        if (added != WallpaperAdd.Ok || id is null)
            return added switch
            {
                WallpaperAdd.NotAPicture => SetupResult.NotAPicture,
                WallpaperAdd.TooLarge => SetupResult.PictureTooLarge,
                WallpaperAdd.BadName => SetupResult.BadPictureName,
                WallpaperAdd.Full => SetupResult.WallpapersFull,
                _ => SetupResult.Unavailable,
            };
        var saved = await FromCore(s => Wallpapered(s, w => w with { Picture = id }));
        if (saved != SetupResult.Ok) store.Remove(id);
        return saved;
    }

    /// <summary>The choice is cleared before the files go, so settings never name a picture that was removed.</summary>
    public async Task<SetupResult> RemoveWallpaperAsync(string id, string? shown)
    {
        if (Wallpapers is not { } store || !store.Ids.Contains(id)) return SetupResult.UnknownWallpaper;
        var saved = await FromPage(shown, s => Wallpapered(s, w => w.Picture == id ? w with { Picture = null } : w));
        if (saved != SetupResult.Ok) return saved;
        return store.Remove(id) ? SetupResult.Ok : SetupResult.PictureNotRemoved;
    }

    public Task<SetupResult> ClosingAsync(bool on, string? shown) => FromPage(shown, s => s with { CloseTools = on });

    public Task<SetupResult> CloseAdministratorsAsync(bool on, string? shown) => FromPage(shown, s => s with { CloseAdministrators = on });

    /// <summary>One tick per post, so a page never overwrites a tick it did not show. Only the exceptions are stored.</summary>
    public Task<SetupResult> ClosingToolAsync(string id, bool close, string? shown)
    {
        if (id is null || !Programs.Closable.Contains(id)) return Task.FromResult(SetupResult.UnknownTool);
        return FromPage(shown, s =>
        {
            var keep = (s.KeepOpen ?? []).Where(k => k != id).ToList();
            if (!close) keep.Add(id);
            return s with { KeepOpen = keep };
        });
    }

    public Task<SetupResult> StartingAsync(bool on, string? shown) => FromPage(shown, s => s with { StartTools = on });

    /// <summary>As <see cref="ClosingToolAsync"/>: one tick per post, only the exceptions stored.</summary>
    public Task<SetupResult> StartingToolAsync(string id, bool start, string? shown)
    {
        if (id is null || !Programs.Startable.Contains(id)) return Task.FromResult(SetupResult.UnknownTool);
        return FromPage(shown, s => start ? StartingOn(s, id)
            : s with { DontStart = [.. (s.DontStart ?? []).Where(k => k != id), id] });
    }

    public Task<SetupResult> DoneAsync(bool later, string? shown) => FromPage(shown, s => s with
    {
        Stored = true, FinishedLater = later,
        // Never ticked by hand means what was found is taken, as the page showed it.
        Tools = s.Tools.Count > 0 ? s.Tools : _detected.Where(d => d.Found).ToDictionary(d => d.Id, _ => true),
    });

    public Task<SetupResult> UsedAsync(string scenario) => FromCore(s => s with { LastScenario = scenario, LastScenarioAt = _clock.GetUtcNow() });
}
