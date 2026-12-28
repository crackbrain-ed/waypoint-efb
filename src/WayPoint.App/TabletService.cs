using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.App;

/// <summary>wayPoint's packages for the sim's tablet: <see cref="TabletPackage"/>, or one held in memory on the fake source.</summary>
public interface ITabletPackage
{
    TabletStatus Look();
    TabletStatus Apply(bool on);
}

/// <summary>Asks the pilot for the Community folder, in a window on the PC.</summary>
public interface ICommunityPicker
{
    /// <summary>Null when the pilot closed it.</summary>
    Task<string?> PickAsync();
}

/// <param name="Running">Whether MSFS runs; null is "can't tell".</param>
public sealed record TabletParts(ITabletPackage Package, Func<bool?> Running, ICommunityPicker Picker);

/// <summary>The fake source: nothing is written anywhere.</summary>
public sealed class HeldTabletPackage : ITabletPackage, ICommunityPicker
{
    private volatile bool _on;
    public TabletStatus Look() => new(_on ? TabletState.Added : TabletState.Off);
    public TabletStatus Apply(bool on) { _on = on; return Look(); }
    public Task<string?> PickAsync() => Task.FromResult<string?>(null);
}

/// <summary>Windows' folder window on the PC.</summary>
public sealed class WindowsCommunityPicker : ICommunityPicker
{
    private readonly Action<Action>? _post;

    public WindowsCommunityPicker(SimSourceKind kind, Action<Action>? post)
    {
        if (kind != SimSourceKind.Real) throw new InvalidOperationException("Only a real run may open the folder window.");
        _post = post;
    }

    /// <summary>wayPoint's own window while it is on the screen, else the dialog could open behind it.</summary>
    public Func<IWin32Window?> Owner { get; set; } = () => null;

    public Task<string?> PickAsync()
    {
        if (_post is not { } post) throw new InvalidOperationException("There is no window to ask on.");
        var picked = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        post(() =>
        {
            try
            {
                using var dialog = new FolderBrowserDialog
                {
                    Description = "Choose the Community folder of MSFS 2024 · wayPoint", UseDescriptionForTitle = true, ShowNewFolderButton = false,
                };
                picked.TrySetResult((Owner() is { } owner ? dialog.ShowDialog(owner) : dialog.ShowDialog()) == DialogResult.OK
                    ? dialog.SelectedPath : null);
            }
            catch (Exception e) { picked.TrySetException(e); }
        });
        return picked.Task;
    }
}

/// <param name="State">off, adds, updates, removes, added, notFound, foreign, failed, someLeft or leftOut. The second to the
/// fourth wait for MSFS to close.</param>
/// <param name="Wanted">The pilot pressed Add and not Remove since.</param>
/// <param name="Unsure">It waits because nothing says whether MSFS runs.</param>
/// <param name="Removing">With notFound only: Remove was pressed, and is done once the folder is known again.</param>
/// <param name="Reason">Windows' own words, with failed only.</param>
/// <param name="Folder">The package folder's name, never a path; with foreign and someLeft only.</param>
public sealed record TabletView(string State, bool Wanted, bool Unsure = false, string? Reason = null, string? Folder = null, bool Removing = false);

public enum TabletAnswer { Ok, NotSaved, Changed, DialogOpen, NoDialog, NotCommunity }

/// <summary>
/// The card "In the sim's tablet": the pilot's press, kept in the settings, and what follows from it. Nothing is written into
/// Community before the first press. After it the package goes in, is updated or goes out as soon as MSFS is closed; the look
/// for that is taken every 5 seconds and ends when it is done.
/// </summary>
public sealed class TabletService(TabletParts parts, SetupService setup, Action<string> log) : IAsyncDisposable
{
    private static readonly TimeSpan Pace = TimeSpan.FromSeconds(5);
    /// <summary>One press or look at a time.</summary>
    private readonly SemaphoreSlim _turn = new(1, 1);
    private readonly CancellationTokenSource _stop = new();
    private Task _loop = Task.CompletedTask;
    /// <summary>What the last press or look led to; null when only looking tells how it stands.</summary>
    private volatile TabletStatus? _status;
    private int _choosing;
    /// <summary>All is in place, a Remove is done, or Windows refused: the loop looks no more. A newer package comes only with a newer
    /// wayPoint, and so with its next start.</summary>
    private bool _settled;
    /// <summary>The unexpected failure the log has already.</summary>
    private string? _fault;

    public void Start() => _loop = Task.Run(async () =>
    {
        using var timer = new PeriodicTimer(Pace);
        try
        {
            do await PollAsync(); while (await timer.WaitForNextTickAsync(_stop.Token));
        }
        catch (OperationCanceledException) { }
    });

    /// <summary>One look, until it has come to an end. From then on only a press or the next start looks again.</summary>
    internal async Task PollAsync()
    {
        await _turn.WaitAsync(_stop.Token);
        try
        {
            if (!_settled) await Follow();
            _fault = null;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Tried again every time, said once.
            if (_fault != e.GetType().Name) log($"The app for the sim's tablet: {_fault = e.GetType().Name}");
        }
        finally { _turn.Release(); }
    }

    /// <summary>In a turn: does what the pilot last pressed. A Remove that has come to its end is forgotten, so that a package put
    /// there later is not taken out. Without the folder it has not: the package may still be in it.</summary>
    private async Task Follow()
    {
        if (setup.SimTablet is not { } on) return;
        // A failure on the way leaves it to the loop to try again.
        _settled = false;
        var status = parts.Package.Apply(on);
        var ended = !on && status.State is not (TabletState.Waits or TabletState.Failed or TabletState.NotFound);
        _settled = ended || status.State is TabletState.Added or TabletState.Failed;
        if (ended) await setup.SimTabletAsync(null);
        _status = ended && status.State != TabletState.SomeLeft ? null : status;
    }

    /// <summary>Whether the sim runs; null is "can't tell".</summary>
    public bool? SimRuns => parts.Running();

    public TabletView View()
    {
        // The loop no longer looks at what is in place: the card does.
        var (wish, status) = (setup.SimTablet, _status is { State: not TabletState.Added } known ? known : parts.Package.Look());
        var state = status.State switch
        {
            TabletState.Waits when wish != true => "removes",
            TabletState.Waits => parts.Package.Look().State == TabletState.Added ? "updates" : "adds",
            var s => System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(s.ToString()),
        };
        return new(state, wish == true, status.State == TabletState.Waits && parts.Running() is null, status.Reason, status.Folder,
            status.State == TabletState.NotFound && wish == false);
    }

    /// <summary>Add (true) or Remove (false), and "Try again" of either.</summary>
    public async Task<TabletAnswer> PressAsync(bool on)
    {
        await _turn.WaitAsync(_stop.Token);
        try
        {
            if (await setup.SimTabletAsync(on) != SetupResult.Ok) return TabletAnswer.NotSaved;
            await Follow();
            return TabletAnswer.Ok;
        }
        finally { _turn.Release(); }
    }

    /// <summary>"Choose the folder": only while none is known, or a package could be left behind in the old one.</summary>
    public async Task<TabletAnswer> ChooseAsync()
    {
        if (Interlocked.Exchange(ref _choosing, 1) == 1) return TabletAnswer.DialogOpen;
        try
        {
            if (View().State != "notFound") return TabletAnswer.Changed;
            string? path;
            try { path = await parts.Picker.PickAsync(); }
            catch (Exception e)
            {
                log($"The folder window failed: {e.GetType().Name}");
                return TabletAnswer.NoDialog;
            }
            if (path is null) return TabletAnswer.Ok;
            if (!TabletPackage.IsCommunity(path)) return TabletAnswer.NotCommunity;
            await _turn.WaitAsync(_stop.Token);
            try
            {
                if (View().State != "notFound") return TabletAnswer.Changed;
                if (await setup.CommunityFolderAsync(path) != SetupResult.Ok) return TabletAnswer.NotSaved;
                _status = null;
                await Follow();
                return TabletAnswer.Ok;
            }
            finally { _turn.Release(); }
        }
        finally { Interlocked.Exchange(ref _choosing, 0); }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _loop;
        // A press under way ends first: it is moving files.
        await _turn.WaitAsync();
    }
}
