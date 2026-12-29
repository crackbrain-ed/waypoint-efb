using System.Collections.Immutable;
using System.Text.RegularExpressions;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Sim;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;

namespace WayPoint.Tests.Net;

/// <summary>
/// The tracker's program: its log and its window. The pages are the real ones as they were read, or examples;
/// which one shows follows from the airline's bookings, the sim and what was pressed.
/// </summary>
internal sealed class TrackerStand(World world)
{
    /// <summary>Nothing of wayPoint's may press them; "Yes" and "No" answer the program's own box.</summary>
    public static IReadOnlyList<string> NeverPressed { get; } = ["Cancel", "Yes", "No"];

    /// <summary>The box that stands over the page.</summary>
    private enum Box { None, Cancels, GoesOn }

    private const string OtherBooking = "900999", Rejected = "Rejected Takeoff, Taxi Out";
    /// <summary>It calls no flight a cruise before it was level for so long, or for the second at the level that is booked.</summary>
    private static readonly TimeSpan ToCruise = TimeSpan.FromMinutes(4), AtBooked = TimeSpan.FromMinutes(1);
    private const double BookedFt = 25000;
    private static readonly PegasusWindow Reader = new(PegasusNames.Shipped, null!, null!);

    private readonly List<string> _written = [];
    private string _phase = "";
    private bool _flew, _over;
    private TimeSpan? _levelSince;
    private int _runs;
    private Box _box;

    public string Page { get; private set; } = "tray";
    public IReadOnlyList<string> Written { get { lock (world.Gate) return [.. _written]; } }

    private Truth Truth => world.Truth;
    private string Booking => world.Airline.Open is [.., var held] ? held.Number : "900001";
    /// <summary>The recording under way.</summary>
    public Tracking? Open => Truth.Trackings.LastOrDefault() is { Cancelled: false } t && Truth.Reports.All(r => r.Booking != t.Booking || r.At < t.At) ? t : null;

    public void Set(string id)
    {
        switch (id)
        {
            case "noWindow" or "cantRead": Show("tray"); break;
            case "notSignedIn": Show("signIn"); break;
            case "noBookings": Show("noFlight"); break;
            case "startOff": Show("bookingNoSim"); break;
            case "tracking": Record(Booking); break;
            case "trackingOther": Record(OtherBooking); break;
            case "endOff": Record(Booking); Phases("TaxiIn", "Shutdown"); break;
            case "end": Record(Booking); Phases("TaxiIn", "Shutdown", "Completed"); Show("completed"); break;
            // For the last the press is still to come: what it does then is what counts.
            case "report" or "sendFails": Record(Booking); Show("summary"); break;
            case "reportComment": Record(Booking); Show("comment"); break;
            case "sent": Record(Booking); Show("summary"); Send(); break;
            case "question": Record(Booking); _box = Box.Cancels; break;
            case "cancelled": Record(Booking); Cancel(Ledger.Pilot); break;
            case "unknown": Show("extra"); break;
            case "kept" or "lost": Record(Booking); Started(); break;
            default: Show(id); break;
        }
    }

    /// <summary>Any page it can draw, those no state of the table stands for among them.</summary>
    public void Show(string page) => (Page, _box) = (page, Box.None);

    /// <summary>Its program came up: it goes on with a recording it still has, or lists the bookings.</summary>
    public void Started()
    {
        _runs++;
        Show("loading");
        world.After(3, () =>
        {
            lock (world.Gate)
            {
                if (Page != "loading") return;
                if (world.Is("pegasus", "notSignedIn", "notice")) { Show(world.Is("pegasus", "notice") ? "notice" : "signIn"); return; }
                if (world.Is("pegasus", "lost") && Open is { } gone) gone.CancelledAt = world.Now;
                Show(Open is null ? Select : "flight");
                if (Open is not null) _box = Box.GoesOn;
            }
        });
    }

    private string Select => world.Airline.Open.Count == 0 ? "noFlight" : "listed";

    public WindowReach Reach => world.Programs.Mode("pegasus") switch
    {
        "admin" => WindowReach.Elevated, "two" => WindowReach.SeveralPrograms, "otherPlace" => WindowReach.OtherPlace, "hung" => WindowReach.CantRead,
        "running" or "asks" => world.Is("pegasus", "cantRead") ? WindowReach.CantRead : Page == "tray" ? WindowReach.TrayOnly : WindowReach.Open, _ => WindowReach.NotRunning,
    };

    public TrackerLook Look(TrackedFlight? flight) =>
        PegasusShapes.Told(Reader.Read(new(Reach) { Window = $"window {_runs}", Elements = Reach == WindowReach.Open ? Drawn() : [] }, flight));

    internal ImmutableList<WindowElement> Drawn()
    {
        var page = Page switch
        {
            "listed" => RealPages.Of("select"),
            "pilot" or "booking" or "flight" => RealPages.Of(Page),
            // The program looks for the sim all the time, and the page goes on by itself once one is loaded.
            "bookingNoSim" when !world.Sim.Loaded => Off(RealPages.Of("booking")),
            "bookingNoSim" => RealPages.Of("booking"),
            "completed" => RealPages.End,
            _ => RealPages.Read(Page, "fixtures", "net", "tracker", "pages.txt"),
        };
        var shown = Truth.Bookings.LastOrDefault(b => b.Number == (Open?.Booking ?? Booking));
        page = [.. page.Select(e => Named(e, shown))];
        if (Page == "listed") page = Others(page);
        // The buttons behind a box are off until it is answered.
        return _box == Box.None ? page : Off(page).Asking("Yes", "No");
    }

    private static WindowElement Named(WindowElement e, Booking? of) =>
        e.Kind == ElementKind.Text ? e with { Name = Regex.Replace(e.Name, "EXA001|XEXA|XEXB", m => Of(of, m.Value)) } : e;

    private static string Of(Booking? shown, string word) => shown is null ? word switch { "EXA001" => "WPT999", "XEXA" => "XEXC", _ => "XEXD" }
        : word switch { "EXA001" => shown.Callsign, "XEXA" => shown.From, _ => shown.To };

    private static ImmutableList<WindowElement> Off(ImmutableList<WindowElement> page) =>
        [.. page.Select(e => e.Name is "Start Flight" or "Complete Flight" ? e with { Enabled = false, Shown = null } : e)];

    /// <summary>With several bookings each has its card.</summary>
    private ImmutableList<WindowElement> Others(ImmutableList<WindowElement> page)
    {
        var into = page.FindIndex(e => e.Kind == ElementKind.List);
        var card = RealPages.Of("select").Where(e => e.In == into).ToList();
        return page.AddRange(world.Airline.Open.SkipLast(1).SelectMany(o => card.Select(e => Named(e, o))));
    }

    public PressResult Press(TrackerStep step, string who)
    {
        world.Ledger.Add(who, Act.Press, "pegasus", step.ToString());
        if (_box != Box.None) return PressResult.NotPressed;
        switch (step)
        {
            case TrackerStep.Continue or TrackerStep.Forward: Then(2, () => Select); break;
            // A new booking is seen by a read of the list alone. Of several the pilot picks one.
            case TrackerStep.Refresh: Then(1, () => world.Airline.Open.Count == 1 ? "pilot" : Select); break;
            case TrackerStep.Next: Then(1, () => world.Sim.Loaded ? "booking" : "bookingNoSim"); break;
            case TrackerStep.Start:
                if (!world.Sim.Loaded || world.Airline.Open.Count == 0) _written.Add("Flight could not be started");
                else world.After(1, () => { lock (world.Gate) Record(Booking); });
                break;
            case TrackerStep.Complete: Then(1, () => "summary"); break;
            case TrackerStep.Submit: Send(); break;
        }
        return PressResult.Pressed;

        void Then(double seconds, Func<string> page) => world.After(seconds, () => { lock (world.Gate) Show(page()); });
    }

    /// <summary>A control that is the pilot's alone. Its log has no word of a cancel.</summary>
    /// <returns>What the press says of itself: the one that opens the box reports an error, though it went through.</returns>
    public bool Press(string control, string who)
    {
        lock (world.Gate)
        {
            world.Ledger.Add(who, Act.Never, "pegasus", control);
            if (control == "Cancel" && _box == Box.None)
            {
                _box = Box.Cancels;
                return false;
            }
            if (_box != Box.None && control == (_box == Box.Cancels ? "Yes" : "No"))
            {
                if (Open is { } open) open.CancelledAt = world.Now;
                Show(Select);
            }
            else if (control is "Yes" or "No") _box = Box.None;
            return true;
        }
    }

    public void Cancel(string who)
    {
        Press("Cancel", who);
        Press("Yes", who);
    }

    /// <summary>It records one flight at a time: another's recording ends the one before.</summary>
    private void Record(string booking)
    {
        if (Open?.Booking != booking)
        {
            if (Open is { } before) before.CancelledAt = world.Now;
            Truth.Trackings.Add(new(booking, world.Now));
            _written.Add($"Telemetry recording started for booking #{booking}");
            (_phase, _flew, _over, _levelSince) = ("", false, false, null);
        }
        Show("flight");
    }

    private void Phases(params string[] names)
    {
        foreach (var name in names) _written.Add($"Flight Phase: {_phase = name}");
    }

    private void Send()
    {
        _written.Add("Sending PIREP");
        if (world.Is("pegasus", "sendFails")) return;
        var booking = Open?.Booking ?? Booking;
        Truth.Reports.Add(new(booking, world.Now));
        // The airline takes the booking off its list and has the pilot where the flight went.
        foreach (var held in Truth.Bookings.Where(b => b.Number == booking)) (held.Flown, held.GoneAt, Truth.PilotAt) = (true, world.Now, held.To);
        world.After(8, () => { lock (world.Gate) if (Page is "summary" or "flight") Show(Select); });
    }

    /// <summary>It follows the aircraft by itself while it records.</summary>
    public void Hear(SimSample sample)
    {
        if (Open is { } held && !world.Programs.Runs("pegasus") && (sample.GroundSpeedKt >= 2 || sample.OnGround == false)) held.Missed = true;
        if (Open is null || _over || Page != "flight" || !world.Programs.Runs("pegasus")) return;
        var (engines, speed, up) = (sample.EnginesRunning.Any(e => e == true), sample.GroundSpeedKt ?? 0, sample.VerticalSpeedFpm ?? 0);
        _flew |= sample.OnGround == false;
        var phase = sample.OnGround == false ? InTheAir(up, sample)
            : !_flew ? speed >= 40 ? "Takeoff" : _phase is "Takeoff" or Rejected ? Rejected : speed >= 2 ? engines ? "TaxiOut" : "Pushback" : _phase == "" ? "CockpitPreparation" : _phase
            : speed >= 40 ? "Landing" : engines ? "TaxiIn" : "Shutdown";
        if (phase == _phase) return;
        Phases(phase);
        if (phase != "Shutdown") return;
        _over = true;
        world.After(0.5, () => { lock (world.Gate) { Phases("Completed"); Page = "completed"; } });
    }

    private string InTheAir(double up, SimSample sample)
    {
        var height = sample.HeightAboveGroundFt;
        var enough = Math.Abs(sample.AltitudeFt - BookedFt ?? BookedFt) <= 300 ? AtBooked : ToCruise;
        _levelSince = Math.Abs(up) > 300 ? null : _levelSince ?? world.Ran;
        if (up > 300) return "Climb";
        if (_levelSince is { } since) return _phase is "Climb" && world.Ran - since >= enough ? "Cruise" : _phase is "Cruise" or "Descent" or "Approach" or "Final Approach" ? _phase : "Climb";
        return _phase is "Approach" && height < 3000 || _phase is "Final Approach" ? "Final Approach" : height < 6000 || _phase is "Approach" ? "Approach" : "Descent";
    }
}

/// <summary>The tracker as one core reaches it, with that core's own place in the log.</summary>
internal sealed class TrackerHand(World world, string core) : ITrackerWindow, IProgramLog
{
    private string? _watch;
    private int _read;

    public Func<string, bool> Allowed { get; set; } = _ => true;

    public Task<TrackerLook> LookAsync(FlightRoles? chosen, TrackedFlight? flight, CancellationToken ct)
    {
        lock (world.Gate) return Task.FromResult(world.Tracker.Look(flight));
    }

    public Task<PressAnswer> PressAsync(TrackerStep step, TrackerLook seen, FlightRoles? chosen, TrackedFlight? flight, Func<bool> goesOut, CancellationToken ct)
    {
        lock (world.Gate)
        {
            var now = world.Tracker.Look(flight);
            var why = !Allowed(PluginActions.Of(step).Action) ? "may" : now.Window != seen.Window || now.Shape != seen.Shape ? "changed"
                : now.Button(step) != ControlState.Enabled ? "control" : ct.IsCancellationRequested || !goesOut() ? "may" : null;
            return Task.FromResult(why is null ? new PressAnswer(world.Tracker.Press(step, core)) : new(PressResult.NotPressed, why));
        }
    }

    /// <summary>A core that has just come, or that watches another flight, begins at the log's end.</summary>
    LogLines IProgramLog.Since(string watch)
    {
        lock (world.Gate)
        {
            var written = world.Tracker.Written;
            var from = watch == _watch ? _read : written.Count;
            (_watch, _read) = (watch, written.Count);
            return new(true, [.. written.Skip(from)]);
        }
    }

    bool? IProgramLog.Back(Func<string, bool> found, CancellationToken ct) => world.Tracker.Written.Reverse().Any(found);
}
