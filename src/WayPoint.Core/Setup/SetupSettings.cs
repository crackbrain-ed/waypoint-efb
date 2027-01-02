using System.Text.Json;

namespace WayPoint.Core.Setup;

/// <summary>The latest plan seen there when the identifier was saved.</summary>
public sealed record PlanProof(string From, string To, DateTimeOffset MadeAt);

/// <summary>An aircraft profile of the pilot's that is switched on: the file's name in its folder, and what it held then.</summary>
public sealed record OwnProfileOn(string File, string Sha256);

public sealed record SetupSettings(
    bool Stored, bool FinishedLater, IReadOnlyList<string> Scenarios, IReadOnlyDictionary<string, bool> Tools,
    [property: OfPlugin, System.Text.Json.Serialization.JsonPropertyName(OldNames.Planner)] PlannerId? Planner, [property: System.Text.Json.Serialization.JsonPropertyName(OldNames.PlannerSkipped)] bool PlannerSkipped, PlanProof? Proof, string? LastScenario, DateTimeOffset? LastScenarioAt,
    [property: OfPlugin, System.Text.Json.Serialization.JsonPropertyName(OldNames.Network)] MemberId? Member = null, [property: System.Text.Json.Serialization.JsonPropertyName(OldNames.NetworkSkipped)] bool MemberSkipped = false, [property: OfPlugin] AirlineSite? Airline = null, bool AirlineSkipped = false,
    bool CloseTools = false, IReadOnlyList<string>? KeepOpen = null, [property: OfPlugin] bool MakePlan = false, [property: OfPlugin] bool BookForMe = false,
    bool StartTools = true, IReadOnlyList<string>? DontStart = null,
    [property: OfPlugin, System.Text.Json.Serialization.JsonPropertyName(OldNames.HandleTracker)] bool HandleTracker = false, [property: OfPlugin] bool SubmitReport = false, bool KeepOnTop = false,
    IReadOnlyList<WayPoint.Core.Apps.PilotApp>? Apps = null,
    WallpaperSettings? Wallpaper = null,
    [property: OfPlugin] bool FileForMe = true, [property: OfPlugin] bool ConnectForMe = true, int Defaults = 0,
    bool PhoneAccess = false, string? PhoneAddress = null, [property: OfPlugin, System.Text.Json.Serialization.JsonPropertyName(OldNames.CreditCeiling)] int CreditCeiling = 2000,
    NotificationSettings? Notifications = null,
    IReadOnlyList<string>? StartOrder = null,
    [property: OfPlugin, System.Text.Json.Serialization.JsonPropertyName(OldNames.PlanInBrowser)] bool PlanInBrowser = false,
    bool KeepAwake = true, bool ChartsButton = true, bool BriefFigures = false,
    bool BackUp = true,
    bool AppVersions = true,
    bool CloseToTray = true,
    bool StartWithWindows = false,
    bool? SimTablet = null, string? CommunityFolder = null, string? SimTabletPc = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<OwnProfileOn>? OwnProfiles = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, JsonElement>? OfPlugins = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? CallMe = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? PluginsOff = null,
    bool CloseAdministrators = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? LeftOff = null)
{
    // The values marked are a plugin's: their names are the file's from before there were plugins, and they are read and written
    // through PluginValues. What a later plugin saves is in OfPlugins, by its own name.

    // AppVersions: wayPoint fetches the list of newer versions and tells of the pilot's apps. Read through SetupService.TellsVersions.
    // SimTablet: wayPoint in the sim's tablet. Null until the pilot's first press, and again once a Remove is done; false while one waits.
    // CloseToTray: closing the window hides it and wayPoint runs on. Off, it ends wayPoint, unless something is under way.
    // StartWithWindows: wayPoint starts in the tray at sign-in. What Windows is told is never read from here, only whether it is on.
    // CloseAdministrators: Windows may be asked for the rights to close apps that run as administrator. Never switched on but by the pilot.
    // CommunityFolder: chosen by the pilot where the sim's own settings name none.
    // PluginsOff: the plugins the pilot switched off, by id, and never a program's: that has its tick. One that is not in it is on.
    // CallMe: what wayPoint calls the pilot, by the rules of PilotName. Personal: only SetupService reads it.
    // LeftOff: what a damaged file has left off and the pilot has not answered yet, by the keys of the class of that name.
    // SimTabletPc: the PC both belong to, not its name. On another PC neither counts: read them through SetupService.

    /// <summary>Goes up with each change <see cref="WithDefaults"/> makes once.</summary>
    internal const int DefaultsNow = 4;

    /// <summary>The most credits a month wayPoint may spend at the source of real flights that has a key (0 to 100,000).</summary>
    public const int MaxCreditCeiling = 100_000;

    /// <summary>
    /// Whether the pilot has this plugin switched on: a program by its tick, any other by its switch. What nothing is saved of is on.
    /// </summary>
    public bool HasOn(Plugins.Contracts.PluginManifest plugin) =>
        plugin.Kind == Plugins.Contracts.PluginKind.App ? Tools.GetValueOrDefault(plugin.Id, true) : PluginsOff?.Contains(plugin.Id) != true;

    /// <summary>The one reading of the second switch: it does nothing without the first, however the file says it.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool SubmitsReport => HandleTracker && SubmitReport;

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
            MakePlan = true, StartTools = true, HandleTracker = true, SubmitReport = true,
        };
        on = on with { CloseTools = true };
        if (Defaults != 1) on = on with { BookForMe = true };
        return (Defaults < 2 ? programs.Order.Migrate(on) : on) with { Defaults = DefaultsNow };
    }
}
