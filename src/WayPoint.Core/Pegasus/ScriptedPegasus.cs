using System.Text.Json;

namespace WayPoint.Core.Pegasus;

/// <summary>
/// For a replay: one script stands for Pegasus's log, its report and its window, so a press writes the line that all
/// three then show. A line with "at" comes at that replay time; a line with "on" comes "after" seconds of
/// <paramref name="clock"/> from the press of that control.
/// </summary>
public sealed class PegasusScript(string path, Func<TimeSpan> elapsed, PegasusNames names, TimeProvider? clock = null)
    : IPegasusLog, IPegasusReport, IPegasusWindow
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

    /// <summary>The presses made, for a test.</summary>
    public IReadOnlyList<PegasusControl> Presses { get { lock (_gate) return _presses.ToList(); } }
    private readonly List<PegasusControl> _presses = [];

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

    PegasusRead IPegasusLog.Read(string watch)
    {
        lock (_gate)
        {
            try
            {
                Advance();
                if (watch != _watch) (_watch, _read) = (watch, _written.Count);
                var signs = _written.Skip(_read).Select(PegasusLines.Sign).OfType<PegasusSign>().ToList();
                _read = _written.Count;
                return new(true, signs);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                return PegasusRead.Unreadable;
            }
        }
    }

    PegasusVerdict IPegasusReport.Read()
    {
        lock (_gate)
        {
            try
            {
                Advance();
                var walk = new ReportWalk();
                for (var i = _written.Count - 1; i >= 0; i--)
                    if (walk.Take(_written[i]) is { } verdict) return verdict;
                return PegasusVerdict.CantTell;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                return PegasusVerdict.CantTell;
            }
        }
    }

    public Task<PegasusLook> LookAsync(string? executable, PegasusFlight? flight, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (_gate) return Task.FromResult(Current(flight));
    }

    private PegasusLook Current(PegasusFlight? flight)
    {
        try { Advance(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new(WindowReach.CantRead);
        }
        if (_page == "tray") return new PegasusLook(WindowReach.TrayOnly).Marked();

        Dictionary<PegasusControl, ControlState> controls = [];
        void Button(PegasusControl control, ControlState state)
        {
            // A button without a known name can't be told from the unnamed ones.
            if (names.Knows(control)) controls[control] = state;
        }
        var look = new PegasusLook(WindowReach.Open) { UnnamedButtons = 7, Window = "script" };
        // A page states its own match; without a complete flight of wayPoint's, nothing can be matched.
        BookingMatch Match(BookingMatch said) => flight is { Complete: true } ? said : BookingMatch.Unknown;
        PegasusLook Flight(PegasusView view, BookingMatch line, BookingMatch fields) =>
            look with { View = view, Cancels = 1, StepButtons = 4, UserLine = Match(line), BookingFields = Match(fields) };
        switch (_page)
        {
            case "notice":
                Button(PegasusControl.Continue, ControlState.Enabled);
                look = look with { View = PegasusView.Notice, NotLoggedIn = true };
                break;
            // As the beta's notice reads: a named button more, and the unnamed ones of its links.
            case "noticeBeta":
                Button(PegasusControl.Continue, ControlState.Enabled);
                look = look with { View = PegasusView.Notice, NotLoggedIn = true, OtherButtons = 1, UnnamedButtons = 9 };
                break;
            case "loading": look = look with { View = PegasusView.Other }; break;
            case "signIn": look = look with { View = PegasusView.Other, NotLoggedIn = true }; break;
            case "noFlight" or "selectStays":
                Button(PegasusControl.Refresh, ControlState.Enabled);
                look = look with { View = PegasusView.Select, NoFlight = true, NoBookings = true };
                break;
            case "listed":
                Button(PegasusControl.Refresh, ControlState.Enabled);
                look = look with { View = PegasusView.Select, NoFlight = true, Listed = Match(BookingMatch.Same) };
                break;
            case "pilot" or "pilotOther":
                Button(PegasusControl.Next, ControlState.Enabled);
                look = Flight(PegasusView.Pilot, _page == "pilot" ? BookingMatch.Same : BookingMatch.Differs, BookingMatch.Unknown);
                break;
            case "booking" or "bookingNoSim":
                Button(PegasusControl.Start, _page == "booking" ? ControlState.Enabled : ControlState.Disabled);
                look = Flight(PegasusView.Booking, BookingMatch.Same, BookingMatch.Same);
                break;
            // An extra page wayPoint does not know, with one OK; its twins name another flight or hold a Cancel too.
            case "extra" or "extraOther" or "extraCancel":
                Button(PegasusControl.Ok, ControlState.Enabled);
                look = look with
                {
                    View = PegasusView.Other, Buttons = _page == "extraCancel" ? 2 : 1, Cancels = _page == "extraCancel" ? 1 : 0,
                    UserLine = _page == "extraOther" ? Match(BookingMatch.Differs) : BookingMatch.Unknown,
                };
                break;
            // The flight view at its end (integrations.md 29), with more icons than the page first recorded; its twin
            // shows another flight's line.
            case "flightEnd" or "flightEndOther":
                Button(PegasusControl.CompleteFlight, ControlState.Enabled);
                look = look with
                {
                    View = PegasusView.Other, Cancels = 1, StepButtons = 4, MayEnd = true, UnnamedButtons = 9, Buttons = 6,
                    UserLine = Match(_page == "flightEnd" ? BookingMatch.Same : BookingMatch.Differs),
                };
                break;
            case "summary" or "comment":
                Button(PegasusControl.Submit, ControlState.Enabled);
                look = look with { Cancels = 1, TextFields = 1, FieldEmpty = _page == "summary" };
                break;
            default:
                look = look with { View = PegasusView.Other };
                Button(PegasusControl.CompleteFlight, _page switch
                {
                    "disabled" => ControlState.Disabled, "twoButtons" => ControlState.Several, _ => ControlState.Enabled,
                });
                look = look with { Cancels = 1, Question = _page is "question" or "warning", OtherButtons = _page == "unknownButton" ? 1 : 0 };
                break;
        }
        return (look with { Controls = controls }).Marked();
    }

    public Task<PressAnswer> PressAsync(
        PegasusControl control, PegasusLook seen, string? executable, PegasusFlight? flight, Func<bool> may, CancellationToken ct)
    {
        PressAnswer Not(string why) => new(PressResult.NotPressed, why);
        lock (_gate)
        {
            if (!names.Proven(control)) return Task.FromResult(Not("unproven"));
            var now = Current(flight);
            if (now.Window != seen.Window || now.Shape != seen.Shape) return Task.FromResult(Not("changed"));
            if (now.Control(control) != ControlState.Enabled) return Task.FromResult(Not("control"));
            if (ct.IsCancellationRequested || !may()) return Task.FromResult(Not("may"));
            _presses.Add(control);
            var on = JsonNamingPolicy.CamelCase.ConvertName(control.ToString());
            foreach (var entry in Entries.Where(e => e.On == on)) _fired.Add((_clock.GetUtcNow().AddSeconds(entry.After), entry));
            return Task.FromResult(new PressAnswer(PressResult.Pressed));
        }
    }
}
