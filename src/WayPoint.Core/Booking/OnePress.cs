using WayPoint.Core.Pages;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Booking;

/// <summary>Where a press was when the plugin's call was over: never handed to the page, taken back before that, or handed over once.</summary>
internal enum Went { Nowhere, TakenBack, ToThePage }

/// <summary>
/// One press on one of the airline's pages. The window makes it before the session is asked, so that a yes can be taken back
/// at every moment until the page has it. It is used up by its first handing over, by <see cref="YesLasts"/> and by <see cref="Over"/>.
/// </summary>
/// <param name="gate">The window's own: a stop, a take-back and the handing over are one after the other.</param>
/// <param name="current">Whether the job it belongs to is still the window's. Asked under the gate.</param>
/// <param name="wanted">Whether the pilot's switch for it is on. Asked at the moment of the handing over, on the plugin's thread.</param>
/// <param name="toPage">Hands the core's command to the page. Called once at most.</param>
internal sealed class OnePress(object gate, TimeProvider clock, Func<bool> current, Func<bool> wanted, Func<Task<PageAnswer?>> toPage) : IOpenForm
{
    /// <summary>
    /// How long the session's yes is good for, if nothing takes it back. The plugin's part is one call without a wait, so this is for
    /// a PC under load alone.
    /// </summary>
    public static readonly TimeSpan YesLasts = TimeSpan.FromSeconds(2);

    private long? _yes;
    private bool _takenBack, _over, _went;
    private readonly TaskCompletionSource<PageAnswer?> _page = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>It was handed to the page: from then on nobody can say that it was not made, but the page itself.</summary>
    public bool WentToThePage
    {
        get { lock (gate) return _went; }
    }

    /// <summary>Nothing of it goes to the page any more. False: it is there already, or it was over.</summary>
    public bool TakeBack()
    {
        lock (gate)
        {
            if (_went || _over) return false;
            return _takenBack = true;
        }
    }

    /// <summary>The session's answer. False: it said no, or took its yes back meanwhile.</summary>
    public bool Yes(bool may)
    {
        lock (gate)
        {
            if (!may || _takenBack || _over)
            {
                _over = true;
                return false;
            }
            _yes = clock.GetTimestamp();
            return true;
        }
    }

    public async Task<Answer<string>> PressAsync(CancellationToken ct)
    {
        static Answer<string> No(string why) => Answer.CantTell<string>(why);
        if (!wanted()) return No("it is switched off");
        lock (gate)
        {
            if (_went || _over || _takenBack || !current() || _yes is not { } yes || clock.GetElapsedTime(yes) > YesLasts)
                return No("the press is not wanted now");
            _went = true;
        }
        // Outside the gate, and what it throws is the page's, not the plugin's.
        try { _ = Hand(toPage()); }
        catch (Exception e) { _page.TrySetException(e); }
        return Json(await _page.Task.WaitAsync(ct)) is { } json ? Answer.Of(json) : No("the page said nothing");
    }

    private async Task Hand(Task<PageAnswer?> said)
    {
        try { _page.TrySetResult(await said); }
        catch (Exception e) { _page.TrySetException(e); }
    }

    // The plugin gets no more than the core takes itself.
    private static string? Json(PageAnswer? answer) => answer?.Json is { Length: <= PluginPages.LongestAnswer } json ? json : null;

    /// <summary>The plugin's call is back, or was given up: nothing it still does reaches the page.</summary>
    public Went Over()
    {
        lock (gate)
        {
            _over = true;
            return _went ? Went.ToThePage : _takenBack ? Went.TakenBack : Went.Nowhere;
        }
    }

    /// <summary>What the page itself said to the press, whatever the plugin made of it. Null: it said nothing, so nobody can tell.</summary>
    public async Task<string?> SaidAsync(CancellationToken stop)
    {
        if (!WentToThePage) return null;
        try { return Json(await _page.Task.WaitAsync(stop)); }
        catch (Exception e) when (e is not OperationCanceledException) { return null; }
    }
}
