using System.Text.Json;
using System.Text.Json.Serialization;
using WayPoint.Core.Insights;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Session;

public enum SimState { Off, Running, Paused, NoData }
public enum ValueState { Ok, Stale, Unavailable }
public enum EndEffect { Nothing, Dropped, NewFlight }

/// <summary>
/// The question as the pilot read it: which interruption, and what each answer does. An answer that no longer
/// matches is refused.
/// </summary>
public sealed record ShownQuestion(
    DateTimeOffset At, EndEffect OnEnd, DateTimeOffset? RecordingSince, DateTimeOffset? KeptSince, int KeptFlights,
    DateTimeOffset? DroppedSince, bool ResumeWaits, bool ResumeSplits);

public sealed record Snapshot(
    DateTimeOffset Now, Sim.SimSourceKind Source, SimView Sim, StageView Stage, FlightView? Flight,
    IReadOnlyDictionary<string, ValueView> Values, RecorderView Recorder, IReadOnlyList<RecentFlightView>? Recent)
{
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public SetupBrief Setup { get; init; } = SetupBrief.None;

    /// <summary>A flight is loaded in the sim now, and not just being loaded. For the notifications; not sent to the page.</summary>
    [JsonIgnore] public bool AircraftLoaded { get; init; }

    /// <summary>The airline's lists, by version only; null without an airline. The long list never goes over the socket.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ListsStamp? Lists { get; init; }

    /// <summary>Where the airline has the pilot and when its page said so; null while it was never read.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Booking.AirlineAirport? AirlineAirport { get; init; }

    /// <summary>The jumpseat at work, or what the last one did; null while there is nothing to say.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Booking.JumpseatView? Jumpseat { get; init; }

    /// <summary>The ticked tools only.</summary>
    public IReadOnlyList<ToolStateView> Tools { get; init; } = [];

    /// <summary>What Start offers; null while a flight is open, as then Start is refused.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Aircraft.StartOffer? Offer { get; init; }

    /// <summary>What is said about closing the tools after the sim has gone; null while there is nothing to say.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Closing.ClosingView? Closing { get; init; }

    /// <summary>Questions and failed starts of the pilot's apps, with or without a flight; null while there are none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<AppNoticeView>? AppNotices { get; init; }

    /// <summary>What a damaged settings file has left off; null once the pilot has answered, and without one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<Setup.LeftOffView>? LeftOff { get; init; }

    /// <summary>The pilot's apps with a newer version; null while there is none, while a flight is open and with the switch off.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Apps.AppUpdatesView? AppUpdates { get; init; }

    /// <summary>Whether wayPoint may use each plugin, by the pilot's switches. A value or a step of one that is off is not wayPoint's.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<Setup.PluginUse>? Plugins { get; init; }

    /// <summary>By way to fly, the plugins that a flight of it needs and that are off; null while none is.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, IReadOnlyList<string>>? Needs { get; init; }

    /// <summary>The picture to draw now; null when none is chosen, and while "plain background in flight" applies.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WallpaperView? Wallpaper { get; init; }

    /// <summary>Panel solidity, Show tips and Reduce movement; null while all three are at their defaults.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LookView? Look { get; init; }

    /// <summary>Until "It's sent" or "Finish without it": the callsign of the newest flight finished without its report seen as sent; empty when unknown.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UnsentReport { get; init; }
    /// <summary>That flight, for "It's sent".</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UnsentReportFlight { get; init; }
    /// <summary>That flight's tracker, by its id, while it can be opened; null when it is unknown or not in use.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UnsentReportTracker { get; init; }
    /// <summary>That flight did not end at its planned airport, so its report is the pilot's.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UnsentReportElsewhere { get; init; }
    /// <summary>How many such flights there are; null below two. "It's sent" answers for the newest, then the next one is told.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? UnsentReportCount { get; init; }
    /// <summary>When the newest of several ended: they may have one callsign. Null when unknown.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? UnsentReportAt { get; init; }
    /// <summary>goes: wayPoint pressed Submit a moment ago. maybe: what came of it is not known. notSent: it stopped before Submit. Null otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UnsentReportStands { get; init; }
    /// <summary>The callsign that "Fly on from here" could not disconnect.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? StillConnected { get; init; }
    /// <summary>The disconnect after parking, while its warning stands and once it was made; null otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NetworkClient.ParkedDisconnectView? ParkedDisconnect { get; init; }
    /// <summary>It was asked for at the end of its warning, and the client has not said yet that it is off.</summary>
    [JsonIgnore] public bool DisconnectGoes { get; init; }
    /// <summary>Its time runs, also before the warning. The PC stays awake for it.</summary>
    [JsonIgnore] public bool DisconnectComes { get; init; }

    /// <summary>No flight is open any more, and what ends the last one still runs: apps close, a report is sent, the client disconnects.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Finishing { get; init; }
    /// <summary>A restart would cut something of a flight. The page asks the same in flightEnd.ts.</summary>
    [JsonIgnore] public bool FlightOpen => Finishing || Flight is { } f && f.Status switch
    {
        FlightStatus.Open => f.Active || f.Start is not null,
        FlightStatus.Interrupted => true,
        FlightStatus.Completed => !f.Closed && !f.AllOver,
        _ => false,
    };

    /// <summary>Why an update or a reset waits; null: it need not.</summary>
    /// <param name="inFlight">What is said during the flight.</param>
    public string? WaitsFor(string inFlight) => !FlightOpen ? null : Finishing ? StillFinishing : Flight switch
    {
        not { OnStand: true } => inFlight,
        { EndQuestion: null, Report: { Sends: not "works" } } => "Your flight report is still open. Answer it on Fly, then try again.",
        { } f when f.EndQuestion is not null || f.Asks.Any(a => a is { State: "current", Countdown: null, Window: not "working" }) => "Your last flight still asks you something. Answer it on Fly, then try again.",
        // It is never put away by itself then.
        _ when Recorder.State == RecorderState.Failed => "wayPoint can't save your last flight. Press Fly on from here on Fly, then try again.",
        _ => StillFinishing,
    };
    private const string StillFinishing = "wayPoint is still finishing your flight. Try again when it has.";

    /// <summary>What was found before a flight of the airline: a booking open, its plan, a flight not over; null while nothing was looked at.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FoundView? Found { get; init; }

    /// <summary>The one flight to fill in next, or why there is none; null while a flight is open or not put away yet.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Insights.SuggestionView? Suggestion { get; init; }

    /// <summary>other: another wayPoint on this PC acts, and this one only shows. taken: it was another's a moment ago. takenInFlight: with a flight that was not dispatched here. Null for a wayPoint alone.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Hand { get; init; }

    /// <summary>Where each step of the flight stands, or of the look before one; null without either.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<StepState>? Steps { get; init; }

    /// <summary>wayPoint's countdown before it presses in the tracker; null while there is none.</summary>
    [JsonPropertyName(OldNames.Tracker), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Tracking.TrackerCountdownView? Tracker { get; init; }

    /// <summary>Whether the pilot is signed in to the sites; null while nothing is known.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, string>? Sessions { get; init; }

    /// <summary>Whether wayPoint came with the installer, and a newer version ready for a restart; null where no updater runs.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Updates.UpdateView? Update { get; init; }

    /// <summary>A backup that failed, or one to put in the place of a damaged flight file; null when there is nothing to say.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BackupNotice? Backup { get; init; }

    /// <summary>wayPoint ended in a crash last time and the pilot has not answered yet; left out when not.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CrashedLastTime { get; init; }
}

/// <param name="State">failed, damaged, replacing, stuck, or beside: a new flight file was started, and a damaged one is still there.</param>
/// <param name="Why">For failed: noRoom, notWhole or cantWrite.</param>
/// <param name="Flight">For failed: the flight it was made after; empty when that can't be told.</param>
/// <param name="At">For damaged and replacing: when the backup was made.</param>
/// <param name="Flights">For damaged and replacing: how many flights it holds.</param>
/// <param name="File">For stuck and beside: the name the pilot's own file has now.</param>
public sealed record BackupNotice(string State, string? Why = null, string? Flight = null, DateTimeOffset? At = null, int? Flights = null, string? File = null);

public sealed record SetupTool(string Id, bool Found, bool Ticked);

/// <param name="Kind">changed: the file is not the one added; failed: the start did not happen.</param>
public sealed record AppNoticeView(string Key, string Id, string Name, string Kind)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Why { get; init; }
}

/// <summary>What the pages need of the setup. It carries no identifier.</summary>
/// <param name="Featured">The scenario the Start page leads with.</param>
/// <param name="Planner">saved, skipped or none.</param>
public record SetupBrief(
    bool Stored, IReadOnlyList<string> Scenarios, string? Featured, DateTimeOffset? FeaturedAt, [property: JsonPropertyName(OldNames.PlannerSaved)] string Planner,
    IReadOnlyList<SetupTool> Tools)
{
    public static SetupBrief None { get; } = new(false, [], null, null, "none", []);

    /// <summary>saved, skipped or none.</summary>
    [JsonPropertyName(OldNames.Network)]
    public string Network { get; init; } = "none";

    /// <summary>saved, skipped or none. The address itself is never in a snapshot.</summary>
    public string Airline { get; init; } = "none";

    /// <summary>wayPoint makes the plan at the planner in its own window. Left out when off.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool MakePlan { get; init; }

    /// <summary>The planner opens in the pilot's browser, not in wayPoint's window. Left out when off.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    [JsonPropertyName(OldNames.PlanInBrowser)]
    public bool PlanInBrowser { get; init; }

    /// <summary>wayPoint books on the airline's site in its own window. Left out when off.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool BookForMe { get; init; }

    /// <summary>wayPoint files the plan on the network in its own window. Left out when off.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool FileForMe { get; init; }

    /// <summary>wayPoint connects and disconnects the client through its plugin. Left out when off.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ConnectForMe { get; init; }

    /// <summary>wayPoint presses in the tracker. Left out when off.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    [JsonPropertyName(OldNames.HandleTracker)]
    public bool HandleTracker { get; init; }

    /// <summary>wayPoint starts the pilot's apps after Dispatch. Left out when off.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool StartTools { get; init; }

    /// <summary>wayPoint also closes apps that run as administrator, once Windows has asked the pilot. Left out when off.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CloseAdministrators { get; init; }

    /// <summary>The Charts button is shown. Left out when off.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ChartsButton { get; init; }
    /// <summary>The three flight boxes and the debrief's summary as figures, not as lines. Left out for lines.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool BriefFigures { get; init; }
}

/// <param name="State">running, notRunning, cantTell, or while wayPoint starts the tools starting, waiting,
/// wasRunning, didntStart or withSim; for the planner planRead, noPlan or cantTell.</param>
public sealed record ToolStateView(string Id, string State);

public sealed record SimView(SimState State, string? Name, DateTimeOffset Since, DateTimeOffset? LastSampleAt, bool FlightLoaded, bool MainMenu, string? LastName)
{
    /// <summary>MSFS's program runs and has not let wayPoint in yet. False once it did, until that program is gone. Left out when false.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Loading { get; init; }
}

/// <param name="Reason">Set when Id is null: simOff, noFlight, notRecording or ambiguous.</param>
public sealed record StageView(FlightStage? Id, DateTimeOffset? Since, string? Reason);

/// <param name="CanSend">wayPoint presses it, or would on "Send it".</param>
/// <param name="MayBeSent">Whether it went through can't be seen.</param>
/// <param name="AfterRestart">The flight was finished before wayPoint started: nothing is pressed before "Send it".</param>
/// <param name="Held">The sentence for the pilot where the end of the flight allows no report; null otherwise.</param>
/// <param name="Sends">wayPoint was told to send it and is at it: works, or waits for what WaitsFor says. Null: it goes only on a press.</param>
public sealed record ReportView(bool CanSend, bool MayBeSent, bool AfterRestart,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Held = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Sends = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WaitsFor = null);

public sealed record FlightView(
    string Id, FlightStatus Status, DateTimeOffset StartedAt, DateTimeOffset? EndedAt,
    IReadOnlyList<StageEntry> Stages, InterruptionView? Interruption, FiguresView Figures, ProfileView Profile,
    bool Active, StartView? Start, bool Closed)
{
    public string? StaticId { get; init; }
    /// <summary>Whether its booking still stands as the tracker starts. Left out before that and once it is off blocks.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BookingStandingView? BookingStanding { get; init; }
    /// <summary>The network showed the flight's plan and no longer does, and the pilot is asked. Left out otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlanGoneView? PlanGone { get; init; }
    /// <summary>"Fly on from here" also disconnects this flight's callsign from the network. Left out when not.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DisconnectsOnNext { get; init; }
    /// <summary>The tracker's report of a finished flight, while it was not seen as sent; null otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ReportView? Report { get; init; }
    /// <summary>What became of the report, for the notifications.</summary>
    [JsonIgnore] public FlightReport? ReportValue { get; init; }
    /// <summary>What opening the planner passes on, slot by slot.</summary>
    public FlightValues Values { get; init; } = null!;
    public PlanView? Plan { get; init; }
    public PlanReadView? PlanRead { get; init; }
    /// <summary>A RoutePlace, a CantTellPlace, or null without a plan.</summary>
    public object? Place { get; init; }
    /// <summary>The aircraft is far from the booked destination and does not come nearer: no time ahead is told. Left out else.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NotHeadingThere { get; init; }
    /// <summary>The question whether the aircraft goes back, or to another airport; null while there is none to show.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GoingAskView? GoingAsk { get; init; }
    /// <summary>The question whether MSFS crashed; null while there is none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HungAskView? HungAsk { get; init; }
    /// <summary>The tracker stopped running in flight; null while it runs, and while that is not known.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TrackerGoneView? TrackerGone { get; init; }
    /// <summary>Null while it goes to the booked destination, as far as anybody said.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GoingToView? GoingTo { get; init; }
    public IReadOnlyList<AskView> Asks { get; init; } = [];
    /// <summary>The programs wayPoint starts for the flight; null without a run.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Starting.StartingView? Starting { get; init; }
    public IReadOnlyList<CheckView> Checks { get; init; } = [];
    /// <summary>What a plugin has on the page of the flight, each under a key that begins with the plugin's id. The page finds it beside the core's own.</summary>
    [JsonExtensionData]
    public Dictionary<string, object>? OfPlugins { get; init; }
    public LoadingView? Loading { get; init; }
    /// <summary>Null for a flight that is not flown on the network.</summary>
    public Network.NetworkView? Network { get; init; }
    /// <summary>The weather at both airports, while the flight is prepared or flown.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Weather.WeatherView? Weather { get; init; }
    /// <summary>In climb and cruise, placed on the plan route: the winds and warnings up to the next gate.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SectorWeatherView? Sector { get; init; }
    /// <summary>The short lines of this stage: the flight brief, the arrival brief or the flight summary; null where there are none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BriefView? Brief { get; init; }
    /// <summary>In cruise: the nearest stretch of the route a warning covers.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WarningAheadView? Warning { get; init; }
    /// <summary>What the program that follows the flight is called, for the notifications.</summary>
    [JsonIgnore] public string? TrackedIn { get; init; }
    /// <summary>From "Step away" until the pilot is back and the connect is asked for. Not while the bar only asks, nor for a connection that ended by itself. For the notifications.</summary>
    [JsonIgnore] public bool SteppedAway { get; init; }
    /// <summary>The tools of this flight's flow, in flow order.</summary>
    public IReadOnlyList<string> Flow { get; init; } = [];
    /// <summary>The pilot may cancel the flight: it has not left the blocks.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CanCancel { get; init; }
    /// <summary>A dispatched flight that has not left the blocks: "stands", "simGone" once MSFS went, or "allGone" after a restart without it. Null anywhere else.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AtGate { get; init; }
    /// <summary>A critical phase of an active flight: no ask is raised or shown but a sign-in or a security check, and no ask toast appears.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Quiet { get; init; }
    /// <summary>The emergency that is on; null otherwise. Every ask, countdown and notification waits for its end.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EmergencyView? Emergency { get; init; }
    /// <summary>It is quiet as the minutes after a rejected take-off still run.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AfterRejected { get; init; }
    /// <summary>The same after an emergency.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AfterEmergency { get; init; }
    /// <summary>Parked elsewhere than planned: the line that says so, and that the flight goes on until the pilot ends it. Null otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? StaysOpen { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EndQuestionView? EndQuestion { get; init; }
    /// <summary>When wayPoint started again in the middle of this flight's end, which goes on. Null otherwise.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? StartedAgainAt { get; init; }
    /// <summary>Finished, and its page stands: what is asked at the stand can be answered.</summary>
    [JsonIgnore] public bool OnStand => Status == FlightStatus.Completed && !Closed;
    /// <summary>Nothing of it is open any more: wayPoint put it away, and only its page stays. Left out when false.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AllOver { get; init; }
    /// <summary>The flight is over, and its report is still open. Left out when false.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool EndOpen { get; init; }
    /// <summary>What is to be told now, in the order it is told; null without any.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FlightAlert>? Alerts { get; init; }
    /// <summary>
    /// What controllers sent the pilot, the newest first; null without any. Somebody else's words: a snapshot goes to an
    /// unlocked page and nowhere else. Never write one to a log or a file, nor take a fixture from a real session.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<NetworkClient.AtcMessageView>? Messages { get; init; }
    /// <summary>When the connection to the network ended in flight without wayPoint's doing, while it lasts.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? OffSince { get; init; }
    /// <summary>The altimeter setting of an open flight; null while it is not read, or not seen to follow the aircraft.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Sim.AltimeterView? Altimeter { get; init; }
    /// <summary>The part of the ground the aircraft is in; null while wayPoint doesn't know, at the stand and in the air.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GroundView? Ground { get; init; }
    /// <summary>The last take-off rejected in this taxi out; null without one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RejectedTakeOff? Rejected { get; init; }
    /// <summary>When each take-off of the flight was rejected, oldest first, also in the air and without the sim; null without one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<DateTimeOffset>? Rejections { get; init; }
    /// <summary>When it climbed again out of each approach, oldest first; a time that was not seen is null. Null without one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<DateTimeOffset?>? GoArounds { get; init; }
    /// <summary>Where on an airport it is, once that held, at the stand too; null while it is not read.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AirportPlaceView? AirportPlace { get; init; }
    /// <summary>The stands and runways that were read, in the order they came; null without any.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<KeptPlaceView>? KeptPlaces { get; init; }
    /// <summary>The ATC online here and ahead; null before the aircraft moves and for a flight that is not flown on a network.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Network.AtcAheadView? Atc { get; init; }
    /// <summary>In cruise and connected under this flight's callsign: the pilot may step away.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CanStepAway { get; init; }
    /// <summary>A time away from the network, from the press to two minutes after the return; null without one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AwayView? Away { get; init; }
    /// <summary>The stretches of this flight off the network so far, in their order, the open one too; null without any. Times and shares only.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<NetworkClient.AwayStretch>? Aways { get; init; }
    /// <summary>The planner's profile chosen on Fly, by the planner's name for it; null is its default for the type.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonPropertyName(OldNames.AircraftProfile)]
    public string? AircraftProfile { get; init; }
    /// <summary>The real flight of the booked route; null until one was looked for.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TwinView? Twin { get; init; }
}

/// <summary>What was typed when Start was pressed.</summary>
public sealed record StartView(string Scenario, string From, string? To, DateTimeOffset At);

/// <summary>A finished flight. <paramref name="From"/> is null for one that began by itself.</summary>
public sealed record RecentFlightView(
    string Id, FlightStatus Status, string? From, string? To, string? Aircraft, DateTimeOffset StartedAt,
    DateTimeOffset? OnBlocksAt, DateTimeOffset? EndedAt, FlightStage? LastStage)
{
    /// <summary>Null for a flight that began by itself.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Scenario { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EndedView? Ended { get; init; }
}

/// <summary>A completed flight, worked out from its stored rows alone.</summary>
/// <param name="TopOfClimbAt">This and the next are null when they can't be told.</param>
public sealed record DebriefView(
    string Id, string? Aircraft, string Source, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, StartView? Start,
    FiguresView Figures, DateTimeOffset? TopOfClimbAt, DateTimeOffset? TopOfDescentAt, ProfileView Profile)
{
    /// <summary>Null where it ended as planned, where nobody can say, and for a flight an older version ended.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EndedView? Ended { get; init; }
    /// <summary>What was seen of its end and what the pilot corrected. Null while the question at its end is open.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EndTold? End { get; init; }
    /// <summary>Of a flight that did not end as planned, without what the plan says of its destination.</summary>
    public DebriefPlan? Plan { get; init; }
    /// <summary>The highest level flown for a while, in feet of pressure altitude.</summary>
    public double? FlownLevelFt { get; init; }
    /// <summary>The stretches flown off the network, oldest first.</summary>
    public IReadOnlyList<NetworkClient.AwayStretch> Aways { get; init; } = [];

    /// <summary>The draft the scores below were worked out with.</summary>
    public string Method { get; init; } = "";
    public IReadOnlyDictionary<string, MetricView> Metrics { get; init; } = new Dictionary<string, MetricView>();
    public ScoreView? Landing { get; init; }
    public ScoreView? Flight { get; init; }
    public IReadOnlyList<GateView> Gates { get; init; } = [];
    public IReadOnlyList<NoteView> Notes { get; init; } = [];
    /// <summary>The short lines every page says about this flight.</summary>
    public WordsView? Words { get; init; }
    /// <summary>The flight summary, as the parked flight shows it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BriefView? Summary { get; init; }
    public LimitsView? Limits { get; init; }
    public BandView? Band { get; init; }
    public TypeView? Type { get; init; }
    /// <summary>Only for the first completed flight of all.</summary>
    public FirstFlightView? First { get; init; }
    public ApproachView? Approach { get; init; }
    /// <summary>The real flight of the booked route and how this one differed; null when none was looked for or found.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RealDebriefView? Real { get; init; }
    /// <summary>The take-offs that were rejected, oldest first; null without one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<RejectedView>? Rejected { get; init; }
    /// <summary>As <see cref="FlightView.GoArounds"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<DateTimeOffset?>? GoArounds { get; init; }
    /// <summary>The flight's emergencies, oldest first; null without one. A fact alone: no value and no note is made of it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<EmergencySpan>? Emergencies { get; init; }
    /// <summary>As <see cref="FlightView.KeptPlaces"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<KeptPlaceView>? KeptPlaces { get; init; }
    /// <summary>As in <see cref="FlightView.GoingTo"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GoingToView? GoingTo { get; init; }
}

/// <param name="Nearest">Nearest first, each with its longest runway. None is told as suitable: what the type needs is not known.</param>
/// <param name="None">noPlace, noList or noneNear where there is nothing to tell.</param>
public sealed record EmergencyView(DateTimeOffset From, EmergencyBy By, IReadOnlyList<NearAirport> Nearest, string? None);

/// <param name="Runway">Both ends of the longest one, "16/34"; null where no length is known.</param>
/// <param name="Wind">Null without a report that says when it was made.</param>
public sealed record NearAirport(string Icao, string? Name, double Nm, string? Runway, double? LengthFt, NearWind? Wind)
{
    /// <summary>Neither a large nor a medium airport.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Small { get; init; }
}

/// <param name="FromDeg">Null for a calm or variable wind.</param>
public sealed record NearWind(int? FromDeg, int Kt, int? GustKt, DateTimeOffset At);

/// <param name="To">Null where its end was not seen.</param>
public sealed record EmergencySpan(DateTimeOffset From, DateTimeOffset? To, EmergencyBy By);

/// <param name="At">When the aircraft was slow again.</param>
/// <param name="TopKt">Null unless the whole roll was read.</param>
/// <param name="Runway">As the sim names it; null where it was not read.</param>
public sealed record RejectedView(DateTimeOffset At, double? TopKt, string? Runway);

/// <summary>The end of a flight that did not go as planned.</summary>
/// <param name="Airport">Null: away from any airport, in the air, or not known.</param>
public sealed record EndedView(EndKind Kind, string? Airport)
{
    public static EndedView? Of(FlightEnd? end) => EndJudge.NotAsPlanned(end) is { } it ? new(it.Kind, it.Airport) : null;
}

public sealed record MetricView(double? Value, string? Unit, Confidence Confidence, string? Reason);
/// <summary>The draft's limits the page names beside a value outside them.</summary>
/// <param name="GMax">Up to this G a touchdown has full marks; the type's own limit is in <see cref="TouchdownView.Limit"/>.</param>
/// <param name="RateNoneFpm">A landing judged by its rate has no points from here on.</param>
public sealed record LimitsView(double PitchMinDeg, double PitchMaxDeg, double BankMaxDeg, double GMax, double LevelFt, double NeedleShare, double SpeedChangeKt,
    double SpeedSpreadKt, double SinkFpm, double SinkSpreadFpm, double RateNoneFpm, PlaceLimitsView Place)
{
    public static LimitsView Of(ScoreDraft draft) => new(draft.PitchMinDeg, draft.PitchMaxDeg, draft.BankMaxDeg, Touchdown.GoodTo, draft.LevelAsPlannedFt, draft.NeedleShare,
        draft.SpeedChangeKt, draft.SpeedSpreadKt, draft.SinkFpm, draft.SinkSpreadFpm, draft.BandToFpm + draft.RateFalloffFpm,
        new(draft.AimingNoneFromFt, draft.AimingFullFromFt, draft.AimingFullToFt, draft.AimingNoneToFt, draft.CentrelineFullFt,
            draft.CentrelineNoneFt, RunwayMatch.AboutAlongFt, RunwayMatch.AboutAcrossFt));
}
/// <summary>The limits of the place on the runway, in feet: past the threshold, and off the centreline.</summary>
/// <param name="AboutAlong">Each limit is wider by this for a place that is only "about", along the runway and across it.</param>
public sealed record PlaceLimitsView(double AimingNoneFrom, double AimingFullFrom, double AimingFullTo, double AimingNoneTo,
    double CentrelineFull, double CentrelineNone, double AboutAlong, double AboutAcross);
/// <summary>The healthy band of the touchdown rate, ft/min.</summary>
public sealed record BandView(double From, double To);
/// <param name="Number">Which flight on this type this one is.</param>
public sealed record TypeView(string? Name, int Number);
/// <param name="LandedAt">The plan's destination, only when the aircraft stopped there.</param>
public sealed record FirstFlightView(string? LandedAt, string? Registration, bool Connected);
public sealed record ApproachView(IReadOnlyList<ApproachPoint> Points, double? TouchdownRateFpm, string? Reason)
{
    /// <summary>Why no point has a flap position or a gear reading, or null. The whole flight's track decides it.</summary>
    public string? FlapsReason { get; init; }
    public string? GearReason { get; init; }
}
/// <summary>A point with no values marks a gap in the recording.</summary>
/// <param name="DistanceNm">Flown from here to the touchdown point.</param>
public sealed record ApproachPoint(double DistanceNm, double? HeightFt, double? SpeedKt, double? SinkFpm, int? Flaps, bool? GearDown);

/// <summary>The weather of the part of the route being flown, from the plan and the warnings already read: nothing is asked for it.</summary>
/// <param name="Gate">topOfClimb, topOfDescent or landing: where it ends.</param>
/// <param name="Winds">The plan's, at the next few waypoints and at the gate; without a value where the plan gives none at the gate.</param>
/// <param name="More">How many waypoints before the gate are not among them.</param>
/// <param name="Warnings">Those that are not over.</param>
/// <param name="Read">whole: only then "none" may be said; part; over: there were warnings on this stretch when they were read, and all of them have ended since; none: not read.</param>
/// <param name="ReadAt">When the warnings were read; null without a read.</param>
public sealed record SectorWeatherView(string Gate, IReadOnlyList<PlanWind> Winds, int More, IReadOnlyList<SectorWarningView> Warnings, string Read, DateTimeOffset? ReadAt);
/// <param name="AheadNm">0 while the aircraft is in it.</param>
/// <param name="From">Null once it holds.</param>
public sealed record SectorWarningView(string Kind, string? Near, double AheadNm, DateTimeOffset? From, DateTimeOffset Until, double? TopFt, bool LevelTold);

public sealed record PlanDurations(int? TaxiOutMin, int? AirMin, int? TaxiInMin, int? BlockMin);
/// <param name="BurnKg">The trip fuel the plan states; null where it states none.</param>
/// <param name="Converted">The plan was made in pounds.</param>
public sealed record DebriefFuel(double? BlockKg, double? BurnKg, double? LandingKg, bool Converted);

public sealed record DebriefPlan(
    PlannedTimes Times, PlanDurations Durations, double? InitialAltitudeFt, string? Callsign, DebriefFuel Fuel,
    IReadOnlyList<PlanFixView> Fixes)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? OriginRunway { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? DestinationRunway { get; init; }
}

public sealed record StageEntry(FlightStage Id, DateTimeOffset? At, bool Repeat);

/// <param name="Name">Null when the sim has no usable one.</param>
/// <param name="Airport">Null only on a runway of no airport that was read.</param>
public sealed record AirportPlaceView(Places.PlaceKind Kind, string? Name, string? Airport);

/// <summary>A <see cref="StagePlace"/> with its stage and the time that began.</summary>
public sealed record KeptPlaceView(FlightStage Stage, DateTimeOffset? At, string Name, string? Airport, DateTimeOffset? RollBegan);

/// <param name="ResumeWaits">Resume would wait for the sim and a flight; else it takes effect at once.</param>
/// <param name="ResumeSplits">The flight had landed: what was recorded after it stays as flights of their own.</param>
/// <param name="OffBlocksAt">This and the next two are from before the interruption only: what End keeps.</param>
public sealed record InterruptionView(
    InterruptionCause Cause, DateTimeOffset At, DateTimeOffset? RecordingSince, FlightStage? StageBefore,
    bool ResumeWaiting, EndEffect OnEnd, DateTimeOffset? KeptSince, int KeptFlights, DateTimeOffset? DroppedSince,
    LastSeenView? LastSeen, bool ResumeWaits, bool ResumeSplits, DateTimeOffset? OffBlocksAt, DateTimeOffset? LandedAt,
    FlightStage? FirstStage)
{
    /// <summary>Set while the aircraft in the sim is too far from the flight to be its own: Resume then waits.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ElsewhereView? Elsewhere { get; init; }
    /// <summary>The question is not asked yet, as the pilot is busy: it comes when that is over, at this time at the latest.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? HeldUntil { get; init; }
}

/// <param name="Airport">Where it stands; null in the air and away from any airport.</param>
/// <param name="Nm">From where the flight was last seen.</param>
/// <param name="SeenInAir">The flight, when it was last seen.</param>
public sealed record ElsewhereView(string? Airport, int Nm, bool SeenInAir);

/// <summary>Worked out from the recorded samples; null means can't tell.</summary>
/// <param name="Readable">False when the recorded track can't be read.</param>
public sealed record FiguresView(
    bool Readable, DateTimeOffset? OffBlocksAt, DateTimeOffset? TakeOffAt, DateTimeOffset? LandedAt, DateTimeOffset? OnBlocksAt,
    double? DistanceNm, double? TrackDeg, double? ApproachLowestFt, TouchdownView? Touchdown, double? FuelUsedKg)
{
    /// <summary>When slew was on between the take-off and the landing; left out where it never was.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public SimStretch? Slew { get; init; }
    /// <summary>When the sim ran faster or slower than the pilot's time, from off blocks to on blocks; left out where it never did.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public RateStretch? SimRate { get; init; }
}

/// <param name="Rate">The highest.</param>
/// <param name="Varied">It had other rates too.</param>
public sealed record RateStretch(DateTimeOffset From, DateTimeOffset To, bool Broken, double Rate, bool Varied);

/// <param name="Broken">Not all the time from the one to the other.</param>
public sealed record SimStretch(DateTimeOffset From, DateTimeOffset To, bool Broken = false);

/// <param name="RateFpm">The sim's touchdown velocity, positive. Null with pitch and bank when the values weren't seen to change.</param>
public sealed record TouchdownView(
    DateTimeOffset At, double? RateFpm, double? PitchDeg, double? BankDeg, double? FuelKg, double? WindFromDeg, double? WindSpeedKt)
{
    /// <summary>The highest G from the contact to 2 s after it; null for a flight recorded without it.</summary>
    public double? PeakG { get; init; }
    /// <summary>The G the pages lead with and its word: both null without a reading that can be one, and then <see cref="GReason"/> says why.</summary>
    public double? G { get; init; }
    public string? Word { get; init; }
    public string? GReason { get; init; }
    /// <summary>The type's, which the word was given by. Null without a G.</summary>
    public Insights.TouchdownLimit? Limit { get; init; }

    internal TouchdownView Judged(double? reading, string? type, string? reason = null)
    {
        var (g, word, why) = Insights.Touchdown.Judge(reading, type, reason: reason);
        return this with { G = g, Word = word, GReason = why, Limit = g is null ? null : Insights.Touchdown.LimitOf(type) };
    }
}

public sealed record ProfileView(IReadOnlyList<ProfilePoint> Points, IReadOnlyList<ProfileGap> Gaps);
/// <param name="HeightFt">Above the departure field, for drawing only: what is said comes from the other fields.</param>
public sealed record ProfilePoint(DateTimeOffset At, double? HeightFt, double? AltitudeFt, double? PressureAltitudeFt, bool? OnGround);
public sealed record ProfileGap(DateTimeOffset From, DateTimeOffset To);

public sealed record LastSeenView(
    DateTimeOffset At, double? Latitude, double? Longitude, double? AltitudeFt, double? PressureAltitudeFt,
    double? HeadingMagneticDeg, double? GroundSpeedKt);

public sealed record ValueView(object? Value, ValueState State, DateTimeOffset? At, string? Reason);

/// <param name="Problem">Why the flight file is not open: store-unavailable, store-newer, store-unreadable, or backups-unavailable: it is missing, and its backups can't be read.</param>
public sealed record RecorderView(RecorderState State, DateTimeOffset? LastSavedAt, string? Problem);

/// <param name="Own">One of the pilot's own pictures, not a shipped one.</param>
public sealed record LookView(int PanelOpacity, bool ShowTips, bool ReduceMotion);
public sealed record WallpaperView(string Id, bool Own, int Strength, string Tint, bool ShowAircraft);

public sealed record ListsStamp(string Version, Booking.Lists.ListsAt At)
{
    /// <summary>The airline's name as read, so the account sheet can say it without fetching the lists.</summary>
    public Booking.AirlineIdentity Airline { get; init; } = Booking.AirlineIdentity.Unknown;
}
