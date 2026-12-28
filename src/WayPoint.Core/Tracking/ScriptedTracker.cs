using System.Collections.Immutable;
using System.Text.Json;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Tracking;

/// <summary>
/// For a replay: one script stands for the tracker's log and its window, so a press writes the line that both
/// then show. A line with "at" comes at that replay time; a line with "on" comes "after" seconds of
/// <paramref name="clock"/> from the press of that button.
/// </summary>
public sealed class ScriptedTracker(string path, Func<TimeSpan> elapsed, TimeProvider? clock = null)
    : IProgramLog, ITrackerWindow
{
    public static IReadOnlyList<string> Names { get; } = ["example", "handled", "send-fails", "tray", "question", "other-booking", "no-sim", "no-flight-view", "listed", "beta", "pilot-first"];

    private sealed record Entry(double At, string? Line, string? Window, string? On, double After);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly object _gate = new();
    private IReadOnlyList<Entry>? _entries;
    private int _due;
    private readonly List<(DateTimeOffset Due, Entry Entry)> _fired = [];
    private readonly List<string> _written = [];
    private string _page = "tray";
    private string? _watch;
    private int _read;

    /// <summary>On unless a test says otherwise: a replay has the pilot's switches, which the worker asks for itself.</summary>
    public Func<string, bool> Allowed { get; set; } = _ => true;

    /// <summary>The presses made, for a test.</summary>
    public IReadOnlyList<TrackerStep> Presses { get { lock (_gate) return _presses.ToList(); } }
    private readonly List<TrackerStep> _presses = [];

    private IReadOnlyList<Entry> Entries => _entries ??= File.ReadLines(path).Where(l => !string.IsNullOrWhiteSpace(l))
        .Select(l => JsonSerializer.Deserialize<Entry>(l, new JsonSerializerOptions(JsonSerializerDefaults.Web))!).ToList();

    /// <summary>Takes up what has come due.</summary>
    private void Advance()
    {
        var timed = Entries.Where(e => e.On is null).ToList();
        for (var now = elapsed().TotalSeconds; _due < timed.Count && timed[_due].At <= now; _due++) Take(timed[_due]);
        var wall = _clock.GetUtcNow();
        foreach (var fired in _fired.Where(f => f.Due <= wall).OrderBy(f => f.Due).ToList())
        {
            _fired.Remove(fired);
            Take(fired.Entry);
        }

        void Take(Entry entry)
        {
            if (entry.Line is { } line) _written.Add(line);
            if (entry.Window is { } window) _page = window;
        }
    }

    LogLines IProgramLog.Since(string watch)
    {
        lock (_gate)
        {
            try
            {
                Advance();
                if (watch != _watch) (_watch, _read) = (watch, _written.Count);
                var lines = _written.Skip(_read).ToImmutableList();
                _read = _written.Count;
                return new(true, lines);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                return LogLines.Unreadable;
            }
        }
    }

    bool? IProgramLog.Back(Func<string, bool> found, CancellationToken ct)
    {
        List<string> lines;
        lock (_gate)
        {
            try { Advance(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                return null;
            }
            lines = _written.ToList();
        }
        lines.Reverse();
        return lines.Any(found);
    }

    public Task<TrackerLook> LookAsync(FlightRoles? chosen, TrackedFlight? flight, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_gate) return Task.FromResult(Current(flight));
    }

    /// <summary>What a page holds that only its line in the log tells.</summary>
    private sealed record Counts(string View, int Unnamed = 7, int Cancels = 0, int Steps = 0, int Fields = 0, int Other = 0, int Buttons = 0,
        string Ok = "missing", bool Empty = false, bool MayEnd = false, FlightMatch Listed = FlightMatch.Unknown);

    private TrackerLook Current(TrackedFlight? flight)
    {
        try { Advance(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new(WindowReach.CantRead);
        }
        if (_page == "tray") return Marked(new(WindowReach.TrayOnly), new("none", Unnamed: 0));

        // A page states its own match; without a complete flight of wayPoint's, nothing can be matched.
        FlightMatch Match(FlightMatch said) => flight is { Complete: true } ? said : FlightMatch.Unknown;
        TrackerLook Page(TrackerPage page, TrackerStep? step = null, ControlState state = ControlState.Enabled) => new(WindowReach.Open)
        {
            Window = "script", Page = page, Step = step,
            Buttons = step is { } its ? ImmutableDictionary<TrackerStep, ControlState>.Empty.Add(its, state) : ImmutableDictionary<TrackerStep, ControlState>.Empty,
        };
        TrackerLook End(TrackerPage page, ControlState state) => Page(page, TrackerStep.Complete, state) with { Step = null };
        switch (_page)
        {
            case "notice": return Marked(Page(TrackerPage.Notice, TrackerStep.Continue) with { SignedOut = true }, new("notice"));
            // As a later version's notice reads: a named button more, and the unnamed ones of its links.
            case "noticeBeta": return Marked(Page(TrackerPage.Notice, TrackerStep.Continue) with { SignedOut = true }, new("notice", Unnamed: 9, Other: 1));
            case "loading": return Marked(Page(TrackerPage.Other), new("other"));
            case "signIn": return Marked(Page(TrackerPage.Other) with { SignedOut = true }, new("other"));
            case "noFlight" or "selectStays":
                return Marked(Page(TrackerPage.Flights, TrackerStep.Refresh) with { NoFlight = true, NoneListed = true }, new("select"));
            case "listed":
            {
                var same = Match(FlightMatch.Same);
                var listed = Page(TrackerPage.Flights, TrackerStep.Refresh) with { NoFlight = true };
                // One that can't be matched is no known page.
                return Marked(same == FlightMatch.Same ? listed : listed with { Step = null }, new("select", Listed: same));
            }
            case "pilot" or "pilotOther":
                return Marked(Page(TrackerPage.Opened, TrackerStep.Next) with { Line = Match(_page == "pilot" ? FlightMatch.Same : FlightMatch.Differs) },
                    new("pilot", Cancels: 1, Steps: 4));
            case "booking" or "bookingNoSim":
                return Marked(Page(TrackerPage.Start, TrackerStep.Start, _page == "booking" ? ControlState.Enabled : ControlState.Disabled) with
                {
                    Line = Match(FlightMatch.Same), Booking = Match(FlightMatch.Same),
                }, new("booking", Cancels: 1, Steps: 4));
            // An extra page wayPoint does not know, with one OK; its twins name another flight or hold a Cancel too.
            case "extra" or "extraOther" or "extraCancel":
            {
                var line = _page == "extraOther" ? Match(FlightMatch.Differs) : FlightMatch.Unknown;
                var forward = _page != "extraCancel" && line != FlightMatch.Differs;
                return Marked((forward ? Page(TrackerPage.Other, TrackerStep.Forward) : Page(TrackerPage.Other)) with { Line = line },
                    new("other", Buttons: _page == "extraCancel" ? 2 : 1, Cancels: _page == "extraCancel" ? 1 : 0, Ok: "enabled"));
            }
            // The open flight at its end (integrations.md 29), with more icons than the page first recorded; its twin
            // shows another flight's line.
            case "flightEnd" or "flightEndOther":
            {
                var line = Match(_page == "flightEnd" ? FlightMatch.Same : FlightMatch.Differs);
                return Marked(End(TrackerPage.Other, ControlState.Enabled) with { Line = line, Completes = line == FlightMatch.Same },
                    new("other", Unnamed: 9, Cancels: 1, Steps: 4, Buttons: 6, MayEnd: true));
            }
            case "summary" or "comment":
                return Marked(Page(TrackerPage.None, TrackerStep.Submit) with
                {
                    Step = null, ReportOpen = true, ReportReady = _page == "summary", Comment = _page == "comment",
                }, new("none", Cancels: 1, Fields: 1, Empty: _page == "summary"));
            default:
                return Marked(End(TrackerPage.Other, _page switch
                {
                    "disabled" => ControlState.Disabled, "twoButtons" => ControlState.Several, _ => ControlState.Enabled,
                }) with { Question = _page is "question" or "warning", Completes = _page is not ("question" or "warning" or "twoButtons" or "unknownButton") },
                    new("other", Cancels: 1, Other: _page == "unknownButton" ? 1 : 0));
        }
    }

    /// <summary>The look with its words for the log, which are its mark too.</summary>
    private static TrackerLook Marked(TrackerLook look, Counts holds)
    {
        static string YesNo(bool value) => value ? "yes" : "no";
        static string Camel(Enum name) => JsonNamingPolicy.CamelCase.ConvertName(name.ToString());
        string Button(TrackerStep step) => Camel(look.Button(step));
        var words = string.Join(' ',
            $"reach={Camel(look.Reach)} view={holds.View} refresh={Button(TrackerStep.Refresh)} start={Button(TrackerStep.Start)}",
            $"completeFlight={Button(TrackerStep.Complete)} submit={Button(TrackerStep.Submit)} continue={Button(TrackerStep.Continue)} next={Button(TrackerStep.Next)}",
            $"ok={holds.Ok} noFlight={YesNo(look.NoFlight)} noBookings={YesNo(look.NoneListed)} question={YesNo(look.Question)} other={holds.Other}",
            $"unnamed={holds.Unnamed} cancels={holds.Cancels} fields={holds.Fields} empty={(holds.Fields == 0 ? "none" : YesNo(holds.Empty))}",
            $"loggedOut={YesNo(look.SignedOut)} steps={holds.Steps} line={Camel(look.Line)} booking={Camel(look.Booking)} listed={Camel(holds.Listed)}",
            $"mayEnd={YesNo(holds.MayEnd)} buttons={holds.Buttons} icons=0 airports=0 scrolls=0");
        return look with { Shape = words, Words = words };
    }

    public Task<PressAnswer> PressAsync(TrackerStep step, TrackerLook seen, FlightRoles? chosen, TrackedFlight? flight, Func<bool> goesOut, CancellationToken ct)
    {
        PressAnswer Not(string why) => new(PressResult.NotPressed, why);
        lock (_gate)
        {
            if (!Allowed(PluginActions.Of(step).Action)) return Task.FromResult(Not("may"));
            var now = Current(flight);
            if (now.Window != seen.Window || now.Shape != seen.Shape) return Task.FromResult(Not("changed"));
            if (now.Button(step) != ControlState.Enabled) return Task.FromResult(Not("control"));
            if (ct.IsCancellationRequested || !goesOut()) return Task.FromResult(Not("may"));
            _presses.Add(step);
            var on = step switch { TrackerStep.Complete => "completeFlight", TrackerStep.Forward => "ok", _ => JsonNamingPolicy.CamelCase.ConvertName(step.ToString()) };
            foreach (var entry in Entries.Where(e => e.On == on)) _fired.Add((_clock.GetUtcNow().AddSeconds(entry.After), entry));
            return Task.FromResult(new PressAnswer(PressResult.Pressed));
        }
    }
}
