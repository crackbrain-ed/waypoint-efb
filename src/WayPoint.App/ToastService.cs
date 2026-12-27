using System.Runtime.InteropServices;
using WayPoint.Core.Notifications;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;

namespace WayPoint.App;

/// <summary>What a press on a notification asks of the window: the flight at its ask, or a debrief.</summary>
public sealed record WindowOpen(string Open, string? Id = null);

/// <summary>
/// Watches the snapshots for the notifications and sends each where <see cref="Places"/> says, while the wayPoint window is not in front;
/// a press on one comes back here. Stop is the bar's own Stop, sent to the session.
/// </summary>
public sealed class ToastService(SnapshotHub hub, Func<NotificationSettings> settings, Func<bool> inFront, Func<bool> locked, Action<string> log,
    Func<string, int, Task> stop, Action<WindowOpen> open) : IAsyncDisposable
{
    private readonly ToastRules _rules = new();
    private readonly CancellationTokenSource _stop = new();
    private Task _loop = Task.CompletedTask;

    /// <summary>Where the notifications go; set before Start.</summary>
    public IToastSender Sender { get; set; } = new NoToasts();

    /// <summary>Where the cards in the sim go; set before Start.</summary>
    public ICardSender CardSender { get; set; } = new NoCards();
    /// <summary>The sim's window is in front; set before Start.</summary>
    public Func<bool> SimInFront { get; set; } = () => false;
    /// <summary>A card would be shown now; set before Start. Without it everything goes to Windows.</summary>
    public Func<Snapshot, bool> CardPossible { get; set; } = _ => false;

    public void Start()
    {
        var channel = hub.Subscribe();
        _loop = Task.Run(async () =>
        {
            try
            {
                await foreach (var snapshot in channel.Reader.ReadAllAsync(_stop.Token)) Look(snapshot);
            }
            catch (OperationCanceledException) { }
            finally { hub.Unsubscribe(channel); }
        });
    }

    /// <summary>One snapshot: what it calls for is shown, what no longer holds is taken away.</summary>
    public void Look(Snapshot snapshot)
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
                    if (show.Place.Windows) Each(() => Sender.Show(show.Toast with { Silent = !allowed.Sound }));
                    if (show.Place.Card) Each(() => CardSender.Show(Cards.Of(show.Toast)));
                }
                else if (change is ToastChange.Hide hide)
                {
                    Each(() => Sender.Hide(hide.Tag));
                    Each(() => CardSender.Hide(hide.Tag));
                }
            }
        }
        catch (Exception e) { log($"Notifications: {e.GetType().Name}."); }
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
                _ = stop(s.FlightId, s.Round).ContinueWith(t => log($"Stop on the notification failed: {t.Exception!.GetBaseException().GetType().Name}."),
                    TaskContinuationOptions.OnlyOnFaulted);
                break;
            case ToastPress.Debrief d: open(new("debrief", d.FlightId)); break;
            case ToastPress.Open: open(new("flight")); break;
            default: log("A notification press wayPoint did not write was ignored."); break;
        }
    }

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

/// <summary>Whether the window in front belongs to wayPoint: its own window, a page window, or a dialog of it.</summary>
internal static class Foreground
{
    public static bool IsOurs()
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero) return false;
        _ = GetWindowThreadProcessId(window, out var process);
        return process == (uint)Environment.ProcessId;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
}
