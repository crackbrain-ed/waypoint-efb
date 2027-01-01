using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Booking;

/// <summary>
/// Notices on the way to the page wayPoint asked for, as pure looks: while they stand it waits for the pilot, and after each of the
/// pilot's own moves it opens that page once more at most. A notice the pilot has open is never taken away.
/// </summary>
internal sealed class NoticesWait(BookingLimits limits)
{
    public enum Then { GoOn, Wait, Say, Reopen }

    private object? _page;
    /// <summary>The page shown is what came of wayPoint's own opening; it stood with notices.</summary>
    private bool _own, _told;

    /// <summary>A page was asked for, and it has not come yet.</summary>
    public bool Opening { get; private set; } = true;

    public void Opened() => Opening = true;

    /// <summary>Told of every page, whatever it shows.</summary>
    public void Seen(object page, bool robot)
    {
        if (!page.Equals(_page)) (_page, _own, Opening, _told) = (page, Opening, false, false);
        // What a security check lets through is still the page asked for.
        Opening |= robot && _own;
    }

    /// <param name="waits">The pilot was told of them.</param>
    /// <param name="through">It is a page the work goes on from.</param>
    /// <param name="still">For how long the page has not changed.</param>
    public Then Look(MustRead? notices, bool waits, bool through, TimeSpan still)
    {
        var told = notices is { Said: true } or { Listed: true, Unread: not null };
        _told |= told;
        // Without a word or a number the list stands in the way only where another page was asked for.
        if (told || notices is { Reading: true } || (notices is { Listed: true } && _own && !_told)) return still >= limits.Settled ? Then.Say : Then.Wait;
        if (!waits || through || (_own && !_told)) return Then.GoOn;
        if (Opening || still < limits.AfterSignIn) return Then.Wait;
        Opened();
        return Then.Reopen;
    }
}
