using WayPoint.Core.Outside;

namespace WayPoint.Core.Pages;

/// <param name="Script">One JavaScript function expression. It is run on the top document with a command as its argument.</param>
/// <param name="Hidden">Told when the pilot closed the shown window, which the host itself only hides.</param>
public sealed record PageRequest(string Title, Uri Start, PageRules Rules, string Script, Action? Hidden = null)
{
    /// <summary>
    /// Told when the pilot presses "Use my browser instead" in the notice for a sign-in that refuses this window. Null: the
    /// notice does not offer it.
    /// </summary>
    public Action? Browser { get; init; }
    /// <summary>The plugin the window is for: it takes its turn at a site of that plugin's own, or it is not opened. Null for the core's own windows.</summary>
    public string? Plugin { get; init; }
    /// <summary>What the pilot calls the account it signs in to, for the notice; null: it has none but the airline's.</summary>
    public string? Account { get; init; }
    /// <summary>Told the status each page of the start address's own site answered with.</summary>
    public Action<int>? Answered { get; init; }
    // Asked before the host opens the start again by itself: true once it may, after any wait. Null: it always may.
    public Func<Task<bool>>? Turn { get; init; }
    // Nothing done in the window files or books: the pilot's button may open the start again after it.
    public bool OnlyTurnsPages { get; init; }
}

/// <summary>Limited: it was never opened, and <see cref="IPageWindowHost.Until"/> says why.</summary>
public enum PageEnd { NotAvailable, Crashed, Limited }

/// <summary>What the script said about one document.</summary>
/// <param name="Document">Goes up when a top navigation is let through, before the new page exists.</param>
/// <param name="Json">The script's answer; null while a page loads.</param>
public sealed record PageAnswer(int Document, Uri Address, string? Json)
{
    /// <summary>
    /// The site's security check (Cloudflare's) stands before the page. No script runs there: the check belongs to the
    /// browser and the pilot, and one that is looked at while it works starts over.
    /// </summary>
    public bool Check { get; init; }
    /// <summary>The page itself was answered with 500 to 599: the site has a fault. No script runs there, so nothing on it is taken for the site's own word.</summary>
    public bool Down { get; init; }
    /// <summary>With <see cref="Down"/>: from when the page may be asked for again. Null: nobody keeps count.</summary>
    public DateTimeOffset? Again { get; init; }
}

/// <summary>For a window the pilot sees: once the wait is over its start is opened anew, and only from the error page that still stands there.</summary>
public sealed class ErrorPage
{
    private (int Document, DateTimeOffset Until, bool Left) _seen;

    /// <param name="held">Why the start may not be opened now. Opened then, it would be refused and never tried again.</param>
    public bool Over(PageAnswer down, DateTimeOffset now, Func<Outside.OutsideHold?> held)
    {
        if (down.Document != _seen.Document) _seen = (down.Document, down.Again ?? now + Outside.OutsidePages.FirstWait, false);
        if (_seen.Left || now < _seen.Until) return false;
        if (held() is { } hold) _seen.Until = hold.At;
        else _seen.Left = true;
        return _seen.Left;
    }
}

/// <summary>A window of the program's own that shows web pages. It knows nothing about the pages it shows.</summary>
public interface IPageWindowHost : IDisposable
{
    /// <summary>Asked before every show and while a window exists. False until wired.</summary>
    Func<bool> MayShow { get; set; }

    /// <summary>Returns at once, and never throws for a missing runtime.</summary>
    IPageWindow Open(PageRequest request, Action<PageEnd> ended);

    /// <summary>When a page may not be opened now because of wayPoint's own limits: what to say, and from when it may. Null: now.</summary>
    /// <param name="keep">Turns at the site that must be left over, for something that matters more.</param>
    OutsideHold? Until(Uri start, int keep = 0) => null;
}

public interface IPageWindow
{
    /// <param name="acts">The command does something on the page, such as a click.</param>
    /// <param name="document">With it, nothing is asked if the top document has changed or a navigation is under way.</param>
    /// <returns>Null: no page yet, closed, or another document.</returns>
    Task<PageAnswer?> AskAsync(string command, bool acts, int? document = null);

    void Go(Uri address);
    /// <summary>The window is wanted on the screen, and in front. A new window is not wanted.</summary>
    void Front();
    // Front on a press of the pilot's: a window that stands on an error opens its start afresh.
    void Again() => Front();
    /// <summary>
    /// The window is wanted on the screen for what it shows: it leaves the front to the sim. Only where nothing in it waits
    /// for the pilot; one that is wanted already stays as it is.
    /// </summary>
    void ShowBehind() => Front();
    /// <summary>The window is not wanted on the screen. Nothing happens to a hidden one.</summary>
    void Hide();
    /// <summary>What the window is called from now on; null: its own title again.</summary>
    void Name(string? title) { }
    void Close();
}
