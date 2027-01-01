using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using WayPoint.Core.Notifications;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;

namespace WayPoint.App;

/// <summary>What a press on a notification asks of the window: the flight at its ask, or a debrief.</summary>
public sealed record WindowOpen(string Open, string? Id = null);

/// <summary>Where the test of the notifications went. Neither: Windows refused it, or its settings are off.</summary>
/// <param name="WindowsOff">It was for Windows too, and Windows' own settings hide wayPoint's notifications.</param>
public sealed record NotifyTested(bool Windows, bool Sim, bool WindowsOff = false);

/// <summary>
/// Watches the snapshots for the notifications and sends each where <see cref="Places"/> says, while the wayPoint window is not in front;
/// a press on one comes back here. Stop is the bar's own Stop, and "Stay connected" the page's, sent to the session.
/// </summary>
public sealed class ToastService(SnapshotHub hub, Func<NotificationSettings> settings, Func<bool> inFront, Func<bool> locked, Action<string> log,
    Func<string, int, Task> stop, Action<WindowOpen> open) : IAsyncDisposable
{
    private readonly ToastRules _rules = new();
    private readonly object _gate = new();
    /// <summary>The tags told in Windows, and the notifications that are a card.</summary>
    private readonly HashSet<string> _inWindows = [];
    private readonly Dictionary<string, Toast> _asCards = [];
    private readonly CancellationTokenSource _stop = new();
    private Task _loop = Task.CompletedTask;

    /// <summary>Where the notifications go; set before Start.</summary>
    public IToastSender Sender { get; set; } = new NoToasts();

    /// <summary>"Stay connected" of that flight, and whether it holds now; set before Start.</summary>
    public Func<string, Task<bool>> Stay { get; set; } = _ => Task.FromResult(false);

    /// <summary>Where the cards in the sim go; set before Start.</summary>
    public ICardSender CardSender { get; set; } = new NoCards();
    /// <summary>The sim's window is in front; set before Start.</summary>
    public Func<bool> SimInFront { get; set; } = () => false;
    /// <summary>A card would be shown now; set before Start. Without it everything goes to Windows.</summary>
    public Func<Snapshot, bool> CardPossible { get; set; } = _ => false;
    /// <summary>Where the test's card goes; set before Start. A test run holds back the cards wayPoint sends by itself, not the one that is asked for.</summary>
    public ICardSender? TestCards { get; set; }
    /// <summary>Only its count that goes forward and its timers are used.</summary>
    public TimeProvider Clock { get; set; } = TimeProvider.System;

    public const string TestTag = "test";
    /// <summary>One test in this time, however often it is pressed.</summary>
    public static readonly TimeSpan TestPause = TimeSpan.FromSeconds(5);
    /// <summary>The app in the sim asks once a second. A card it has not taken by then went nowhere.</summary>
    public static readonly TimeSpan TestWaits = TimeSpan.FromSeconds(3);
    private long? _tested;

    public void Start()
    {
        var channel = hub.Subscribe();
        _loop = Task.WhenAll(Task.Run(async () =>
        {
            try
            {
                await foreach (var snapshot in channel.Reader.ReadAllAsync(_stop.Token)) Look(snapshot);
            }
            catch (OperationCanceledException) { }
            finally { hub.Unsubscribe(channel); }
        }), Task.Run(async () =>
        {
            using var second = new PeriodicTimer(TimeSpan.FromSeconds(1));
            try
            {
                while (await second.WaitForNextTickAsync(_stop.Token)) Watch();
            }
            catch (OperationCanceledException) { }
        }));
    }

    /// <summary>One snapshot: what it calls for is shown, what no longer holds is taken away.</summary>
    public void Look(Snapshot snapshot)
    {
        lock (_gate) Tell(snapshot);
        Watch();
    }

    /// <summary>Once a second: a card the sim did not show goes to Windows, once, if it would be told there now.</summary>
    public void Watch()
    {
        lock (_gate)
        {
            try
            {
                if (CardSender.Late() is not { Count: > 0 } late) return;
                var (allowed, facts, shut) = (settings(), new PlaceFacts(inFront(), false, false, false), locked());
                foreach (var tag in late)
                {
                    if (!_asCards.TryGetValue(tag, out var toast) || !ToastRules.Allowed(toast.Kind, allowed)
                        || !Places.Of(toast.Kind, NotifyWhere.Windows, facts, shut).Windows || shut && ToastRules.HasWords(toast.Kind, tag)) continue;
                    ToWindows(toast, allowed);
                    CardSender.Sent(tag);
                }
            }
            catch (Exception e) { log($"Notifications: {e.GetType().Name}."); }
        }
    }

    private void Tell(Snapshot snapshot)
    {
        try
        {
            var allowed = settings();
            var ours = inFront();
            var facts = new PlaceFacts(ours, !ours && SimInFront(), CardPossible(snapshot), snapshot.Flight?.SteppedAway == true);
            foreach (var change in _rules.Look(snapshot, allowed, ours, locked(), facts))
            {
                if (change is ToastChange.Show show)
                {
                    // Told again under the same tag, the number of messages may go to another place than before: the old one must not stay there.
                    var tag = show.Toast.Tag;
                    if (show.Place.Windows) ToWindows(show.Toast, allowed);
                    else if (_inWindows.Remove(tag)) Each(() => Sender.Hide(tag));
                    if (show.Place.Card)
                    {
                        _asCards[tag] = show.Toast;
                        Each(() => CardSender.Show(Cards.Of(show.Toast) with { InWindows = show.Place.Windows }));
                    }
                    else if (_asCards.Remove(tag)) Each(() => CardSender.Hide(tag));
                }
                else if (change is ToastChange.Hide hide)
                {
                    _inWindows.Remove(hide.Tag);
                    _asCards.Remove(hide.Tag);
                    Each(() => Sender.Hide(hide.Tag));
                    Each(() => CardSender.Hide(hide.Tag));
                }
            }
        }
        catch (Exception e) { log($"Notifications: {e.GetType().Name}."); }
    }

    /// <summary>
    /// "Send a test": a notification with fixed words where the choice says, and the answer is where it really went. A card counts once
    /// the app in the sim has taken it; one it does not take is withdrawn, and Windows has the test then. Null: the last test was just now.
    /// </summary>
    public async Task<NotifyTested?> TestAsync()
    {
        lock (_gate)
        {
            var now = Clock.GetTimestamp();
            if (_tested is { } last && Clock.GetElapsedTime(last, now) < TestPause) return null;
            _tested = now;
        }
        var on = settings();
        var toast = new Toast(TestTag, ToastKind.Test, "Test notification", "This is how a notification looks here.", []) { Silent = !on.Sound };
        var place = Places.OfTest(on.Where, CardPossible(hub.Latest));
        var off = false;
        var windows = place.Windows && await InWindows();
        var sim = place.Card && await InSim();
        if (!windows && !sim && !place.Windows) windows = await InWindows();
        return new(windows, sim, off);

        // Not on the thread of the request: Windows may take its time.
        Task<bool> InWindows() => Task.Run(() =>
        {
            try
            {
                off = Sender.Shows() == false;
                return !off && Sender.Show(toast);
            }
            catch (Exception e)
            {
                log($"Notifications: {e.GetType().Name}.");
                return false;
            }
        });

        async Task<bool> InSim()
        {
            var cards = TestCards ?? CardSender;
            var from = Clock.GetTimestamp();
            // Windows gets it from here if it must, so the deck does not name it as late.
            cards.Show(Cards.Of(toast) with { InWindows = true });
            while (Clock.GetElapsedTime(from) < TestWaits)
            {
                if (cards.Fetched(TestTag)) return true;
                await Task.Delay(TimeSpan.FromMilliseconds(100), Clock);
            }
            return cards.Fetched(TestTag, orHide: true);
        }
    }

    private void ToWindows(Toast toast, NotificationSettings allowed)
    {
        _inWindows.Add(toast.Tag);
        Each(() => Sender.Show(toast with { Silent = toast.Silent || !allowed.Sound }));
    }

    /// <summary>One place that fails takes nothing away from the other. The log has no words of a notification.</summary>
    private void Each(Action send)
    {
        try { send(); }
        catch (Exception e) { log($"Notifications: {e.GetType().Name}."); }
    }

    /// <summary>
    /// The tray icon's own words. Windows' balloon has no silent form, so with "Sound" off they go the way of the other notifications.
    /// Where that way is closed the balloon still comes: the words matter more than the sound.
    /// </summary>
    public async Task TellAsync(string text, Action<string> balloon)
    {
        var told = false;
        try
        {
            // Not on the window's thread: Windows may take its time.
            if (!settings().Sound) told = await Task.Run(() => Sender.Show(new("tray", ToastKind.Tray, "wayPoint", text, []) { Silent = true }));
        }
        catch (Exception e) { log($"Notifications: {e.GetType().Name}."); }
        if (!told) balloon(text);
    }

    /// <summary>A press on a notification, with the arguments wayPoint wrote.</summary>
    public void Pressed(string arguments)
    {
        switch (ToastPress.Parse(arguments))
        {
            case ToastPress.Stop s:
                Sent(stop(s.FlightId, s.Round), "Stop");
                break;
            case ToastPress.Stay s: Sent(StayOrOpen(s.FlightId), "Stay connected"); break;
            case ToastPress.Debrief d: open(new("debrief", d.FlightId)); break;
            case ToastPress.Open: open(new("flight")); break;
            default: log("A notification press wayPoint did not write was ignored."); break;
        }
    }

    /// <summary>Windows takes the notification away with the press. Where it did not work, the page comes forward and says how it stands.</summary>
    private async Task StayOrOpen(string flightId)
    {
        var stays = false;
        try { stays = await Stay(flightId); }
        finally { if (!stays) open(new("flight")); }
    }

    private void Sent(Task going, string press) => _ = going.ContinueWith(t => log($"{press} on the notification failed: {t.Exception!.GetBaseException().GetType().Name}."),
        TaskContinuationOptions.OnlyOnFaulted);

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _loop;
        _stop.Dispose();
    }

    private sealed class NoToasts : IToastSender
    {
        public bool Show(Toast toast) => false;
        public void Hide(string tag) { }
    }

    private sealed class NoCards : ICardSender
    {
        public void Show(SimCard card) { }
        public void Hide(string tag) { }
    }
}

/// <summary>Whose window is in front.</summary>
internal static class Foreground
{
    /// <summary>wayPoint's: its own window, a page window, or a dialog of it.</summary>
    public static bool IsOurs() => Front() == (uint)Environment.ProcessId;

    /// <summary>The sim's. Only the name of its process is read; where it can't be read, the sim is not in front.</summary>
    public static bool IsSim()
    {
        if (Front() is not { } id) return false;
        try
        {
            using var process = Process.GetProcessById((int)id);
            return IsSim(process.ProcessName);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception) { return false; }
    }

    internal static bool IsSim(string process) => process.Equals(ProgramList.SimProcess, StringComparison.OrdinalIgnoreCase);

    private static uint? Front()
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero) return null;
        _ = GetWindowThreadProcessId(window, out var process);
        return process;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
}
