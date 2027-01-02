using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Tracking;

/// <summary>The window of the flight's tracker, as the worker looks at it and presses in it.</summary>
public interface ITrackerWindow
{
    /// <summary>Whether the pilot's switch for this action (one of <see cref="Capability.Actions"/>) is on.</summary>
    Func<string, bool> Allowed { get; set; }

    /// <summary>It does not throw, except for the token.</summary>
    /// <param name="flight">Whom the flight chose: its tracker is asked and no other.</param>
    /// <param name="expected">What the window is compared with.</param>
    Task<TrackerLook> LookAsync(FlightRoles? flight, TrackedFlight? expected, CancellationToken ct);

    /// <summary>One press at most. Once it returned, or threw, nothing of it is pressed any more.</summary>
    /// <param name="seen">The look it was decided on.</param>
    /// <param name="goesOut">Asked once and last, right before the press: false when it was taken back or may not be made now, and then it is not. Safe on any thread.</param>
    Task<PressAnswer> PressAsync(TrackerStep step, TrackerLook seen, FlightRoles? flight, TrackedFlight? expected, Func<bool> goesOut, CancellationToken ct);

    /// <summary>
    /// Brings the tracker's hidden window back behind what is in front, for this step's press. It presses nothing, and only the next look says
    /// what came of it. False where it was not done.
    /// </summary>
    /// <param name="may">Asked last, right before it.</param>
    Task<bool> ShowAsync(TrackerStep step, FlightRoles? flight, Func<bool> may, CancellationToken ct) => Task.FromResult(false);
}

/// <summary>
/// The press under way, from the core's decision on. The window's service presses only by it, so what the plugin says or does can
/// neither make a press nor tell of one: this object knows whether it was made.
/// </summary>
/// <param name="seen">The look it was decided on.</param>
/// <param name="control">The declared control of that look; null when there is none, and then nothing is pressed.</param>
public sealed class WindowPress(string plugin, int number, TrackerStep step, string? control, TrackerLook seen, Func<bool> goesOut)
{
    private const int Open = 0, Out = 1, Over = 2;
    private int _at;
    private volatile bool _made;
    private volatile string? _why;

    public string Plugin => plugin;
    public int Number => number;
    public TrackerStep Step => step;
    /// <summary>The one button this press may be.</summary>
    public string? Control => control;

    /// <summary>
    /// The window is still what the press was decided on: the same window of the same run of the program, by the service's own
    /// reading, and the same page with the same match with the flight. Asked before every press.
    /// </summary>
    /// <param name="window">The window as the service read it now.</param>
    /// <param name="now">What the plugin says of it now.</param>
    public bool Holds(string? window, TrackerLook? now) => now is not null && window is not null && window == seen.Window && now.Window == window
        && now.Reach == seen.Reach && seen.Shape is not null && now.Shape == seen.Shape && now.Page == seen.Page && now.Step == seen.Step
        && now.Line == seen.Line && now.Booking == seen.Booking && now.Question == seen.Question && now.Forward == seen.Forward
        && now.Completes == seen.Completes && now.ReportReady == seen.ReportReady && now.Buttons is not null && now.Button(step) == seen.Button(step);

    /// <summary>Why it was not made, in one of the service's fixed words. The first that is said counts.</summary>
    public void Not(string why) => _why ??= why;

    /// <summary>Asked last, right before the button's own action. From true on the press may have been made; it is said once at most.</summary>
    public bool GoesOut()
    {
        if (Volatile.Read(ref _at) != Open) return false;
        if (!goesOut())
        {
            Not("may");
            return false;
        }
        if (Interlocked.CompareExchange(ref _at, Out, Open) == Open) return true;
        Not("given up");
        return false;
    }

    /// <summary>The button's action came back.</summary>
    public void Made() => _made = true;

    /// <summary>
    /// It is over: <see cref="GoesOut"/> is false from here on. Not made while it never went out, whatever anybody says of it, and
    /// "can't tell" when it went out and did not come back.
    /// </summary>
    public PressAnswer End(string why) => Interlocked.CompareExchange(ref _at, Over, Open) != Out ? new(PressResult.NotPressed, _why ?? why)
        : _made ? new(PressResult.Pressed) : new(PressResult.CantTell, why);
}

/// <summary>Where the press under way is known to the service that makes it. One at a time; null when there is none.</summary>
public sealed class WindowPresses
{
    private volatile WindowPress? _underWay;

    public WindowPress? UnderWay { get => _underWay; set => _underWay = value; }
}

public static class TrackerSteps
{
    /// <summary>The steps whose button the plugin has declared: no other can be pressed.</summary>
    public static IReadOnlySet<TrackerStep> Of(PluginManifest? tracker) => (tracker?.Window?.Controls ?? []).SelectMany(c => c.For).ToHashSet();

    /// <summary>The button this step means on this page: the declared one of the step, and for a forward step the one the look names. Null without it.</summary>
    public static string? ControlOf(PluginManifest? tracker, TrackerStep step, TrackerLook seen) => (tracker?.Window?.Controls ?? [])
        .Where(c => c.For.Contains(step) && (step != TrackerStep.Forward || c.Key == seen.Forward)).Select(c => c.Key).ToList() is [var one] ? one : null;
}

/// <summary>The real window: the tracker's plugin looks and presses, through its guard and the core's actions.</summary>
public sealed class PluginTrackerWindow : ITrackerWindow
{
    /// <summary>Less than any call into a plugin may take, so a press given up for its time is no fault of the plugin.</summary>
    private static readonly TimeSpan PressLimit = TimeSpan.FromSeconds(9);
    private const int LongestMark = 2000, LongestKey = 60;

    private readonly WindowPresses _presses;
    private readonly TimeSpan _limit;
    private readonly PluginActions _actions;
    private readonly Func<string, Func<bool>, CancellationToken, Task<bool>>? _show;
    private int _number;

    /// <param name="limit">A test's own.</param>
    /// <param name="show">Brings back the window of this plugin's program. Without it none is.</param>
    public PluginTrackerWindow(WindowPresses presses, TimeSpan? limit = null, Func<string, Func<bool>, CancellationToken, Task<bool>>? show = null) =>
        (_presses, _limit, _actions, _show) = (presses, limit ?? PressLimit, new(action => Allowed(action)), show);

    /// <summary>Nothing is, until the worker says how the switches stand.</summary>
    public Func<string, bool> Allowed { get; set; } = _ => false;

    public async Task<TrackerLook> LookAsync(FlightRoles? flight, TrackedFlight? expected, CancellationToken ct)
    {
        if (flight?.Of<IFlightTracker>() is not { } tracker) return new(WindowReach.CantRead);
        var said = await tracker.AskAsync((t, stop) => t.LookAsync(expected, stop), ct);
        return said.Is(out var look) && InOrder(look) ? look : new(WindowReach.CantRead);
    }

    public Task<bool> ShowAsync(TrackerStep step, FlightRoles? flight, Func<bool> may, CancellationToken ct) =>
        _show is not null && flight?.Of<IFlightTracker>() is { Plugin: var plugin } && Allowed(PluginActions.Of(step).Action)
            ? _show(plugin.Id, may, ct) : Task.FromResult(false);

    /// <summary>A look that holds something there is not says nothing at all.</summary>
    private static bool InOrder(TrackerLook look) => Enum.IsDefined(look.Reach) && Enum.IsDefined(look.Page) && Enum.IsDefined(look.Line) && Enum.IsDefined(look.Booking)
        && (look.Step is not { } step || (Enum.IsDefined(step) && step is not (TrackerStep.Complete or TrackerStep.Submit)))
        && look.Buttons is { } buttons && buttons.All(b => Enum.IsDefined(b.Key) && Enum.IsDefined(b.Value))
        && look.Window is null or { Length: <= LongestMark } && look.Shape is null or { Length: <= LongestMark }
        && look.Words is null or { Length: <= LongestMark } && look.Forward is null or { Length: <= LongestKey };

    public async Task<PressAnswer> PressAsync(TrackerStep step, TrackerLook seen, FlightRoles? flight, TrackedFlight? expected, Func<bool> goesOut, CancellationToken ct)
    {
        if (flight?.Of<IFlightTracker>() is not { Plugin: var plugin }) return new(PressResult.NotPressed, "no tracker");
        if (ct.IsCancellationRequested) return new(PressResult.NotPressed, "given up");
        var way = new WindowPress(plugin.Id, Interlocked.Increment(ref _number), step, TrackerSteps.ControlOf(plugin.Manifest, step, seen), seen, goesOut);
        var press = new TrackerPress(way.Number, step, expected);
        // Not linked to ct: whoever takes the press back is the session's thread, and nothing of the plugin's runs on that.
        // Not disposed either, as it may still be cancelling when the press is over.
        var limit = new CancellationTokenSource();
        limit.CancelAfter(_limit);
        using var taken = ct.Register(() => _ = limit.CancelAsync());
        // Said here, for it is the pilot who took it back; the action itself is not called then either.
        if (!Allowed(PluginActions.Of(step).Action)) way.Not("may");
        var why = "failed";
        try
        {
            _presses.UnderWay = way;
            // What it answers is not looked at: the press itself says what became of it.
            await (step switch
            {
                TrackerStep.Complete => _actions.DoAsync<ICompletesFlights>(flight, (t, stop) => t.CompleteAsync(press, stop), limit.Token),
                TrackerStep.Submit => _actions.DoAsync<ISubmitsReports>(flight, (t, stop) => t.SubmitAsync(press, stop), limit.Token),
                _ => _actions.DoAsync<IStartsFlights>(flight, (t, stop) => t.StartAsync(press, stop), limit.Token),
            });
        }
        catch (OperationCanceledException) { why = ct.IsCancellationRequested ? "given up" : "time"; }
        finally
        {
            _presses.UnderWay = null;
            limit.CancelAfter(Timeout.InfiniteTimeSpan);
        }
        return way.End(why);
    }
}
