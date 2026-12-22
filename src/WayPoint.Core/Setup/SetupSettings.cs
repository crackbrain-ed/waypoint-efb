using System.Text.Json;

namespace WayPoint.Core.Setup;

/// <summary>The latest plan seen there when the identifier was saved.</summary>
public sealed record PlanProof(string From, string To, DateTimeOffset MadeAt);

/// <summary>An aircraft profile of the pilot's that is switched on: the file's name in its folder, and what it held then.</summary>
public sealed record OwnProfileOn(string File, string Sha256);

public sealed record SetupSettings(
    bool Stored, bool FinishedLater, IReadOnlyList<string> Scenarios, IReadOnlyDictionary<string, bool> Tools,
    [property: OfPlugin] PlannerId? SimBrief, bool SimBriefSkipped, PlanProof? Proof, string? LastScenario, DateTimeOffset? LastScenarioAt,
    [property: OfPlugin] MemberId? Vatsim = null, bool VatsimSkipped = false, [property: OfPlugin] AirlineSite? Airline = null, bool AirlineSkipped = false,
    bool CloseTools = false, IReadOnlyList<string>? KeepOpen = null, [property: OfPlugin] bool MakePlan = false, [property: OfPlugin] bool BookForMe = false,
    bool StartTools = true, IReadOnlyList<string>? DontStart = null,
    [property: OfPlugin] bool HandlePegasus = false, [property: OfPlugin] bool SubmitReport = false, bool KeepOnTop = false,
    IReadOnlyList<WayPoint.Core.Apps.PilotApp>? Apps = null,
    WallpaperSettings? Wallpaper = null,
    [property: OfPlugin] bool FileForMe = true, [property: OfPlugin] bool ConnectForMe = true, int Defaults = 0,
    bool PhoneAccess = false, string? PhoneAddress = null, [property: OfPlugin] int Fr24Ceiling = 2000,
    NotificationSettings? Notifications = null,
    IReadOnlyList<string>? StartOrder = null,
    [property: OfPlugin] bool SimBriefInBrowser = false,
    bool KeepAwake = true, bool ChartsButton = true, bool BriefFigures = false,
    bool BackUp = true,
    bool? SimTablet = null, string? CommunityFolder = null, string? SimTabletPc = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<OwnProfileOn>? OwnProfiles = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, JsonElement>? OfPlugins = null)
{
    // The values marked are a plugin's: their names are the file's from before there were plugins, and they are read and written
    // through PluginValues. What a later plugin saves is in OfPlugins, by its own name.

    /// <summary>The pilot's id on this flying network; null when none is saved, or the network is another one.</summary>
    public MemberId? MemberOn(string? network) => network == Setup.Tools.Vatsim ? Vatsim : null;

    // SimTablet: wayPoint in the sim's tablet. Null until the pilot's first press, and again once a Remove is done; false while one waits.
    // CommunityFolder: chosen by the pilot where the sim's own settings name none.
    // SimTabletPc: the PC both belong to, not its name. On another PC neither counts: read them through SetupService.

    /// <summary>SimBrief's page opens in wayPoint's own window, unless the pilot chose their browser.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool SimBriefInWindow => !SimBriefInBrowser;

    /// <summary>Goes up with each change <see cref="WithDefaults"/> makes once.</summary>
    internal const int DefaultsNow = 4;

    /// <summary>The most credits a month wayPoint may spend at Flightradar24 (0 to 100,000).</summary>
    public const int MaxFr24Ceiling = 100_000;

    /// <summary>The one reading of the second switch: it does nothing without the first, however the file says it.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool SubmitsReport => HandlePegasus && SubmitReport;

    /// <summary>wayPoint presses in the tracker's window, under the name this setting is saved with.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HandlesTracker => HandlePegasus;

    /// <summary>A first start: everything wayPoint can do is on.</summary>
    public static SetupSettings Empty { get; } =
        new SetupSettings(false, false, [], new Dictionary<string, bool>(), null, false, null, null, null).WithDefaults(ProgramList.SimOnly);

    /// <summary>Stands while a settings file is there but can't be read: the pilot's choices aren't known, so nothing is switched on.</summary>
    public static SetupSettings Unread { get; } = new(false, false, [], new Dictionary<string, bool>(), null, false, null, null, null);

    /// <summary>
    /// Settings from before everything was on from the start are switched on once. The choices about single apps are the
    /// pilot's own and stay. Settings from before the one start order (below 2) get theirs once: a second move would read
    /// the first one's result as the pilot's own choice. 1.0.2 wrote "Book for me" as off
    /// whatever the pilot had, under the same number as 1.0.1: it is switched on once for both. Closing the apps after MSFS
    /// is on since 1.0.6, switched on once for everyone; nothing else of 1.0.3 to 1.0.5 changes.
    /// </summary>
    public SetupSettings WithDefaults(ProgramList programs)
    {
        if (Defaults >= DefaultsNow) return this;
        if (Defaults == 3) return this with { CloseTools = true, Defaults = DefaultsNow };
        var on = Defaults >= 1 ? this : this with
        {
            MakePlan = true, StartTools = true, HandlePegasus = true, SubmitReport = true,
        };
        on = on with { CloseTools = true };
        if (Defaults != 1) on = on with { BookForMe = true };
        return (Defaults < 2 ? programs.Order.Migrate(on) : on) with { Defaults = DefaultsNow };
    }
}
