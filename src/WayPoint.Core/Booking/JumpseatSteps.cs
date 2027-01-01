using System.Text.Json.Serialization;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Booking;

public enum JumpseatAt
{
    // At work.
    Working,
    // The pilot has something to do in the window; wayPoint goes on by itself after it.
    SignedOut, ChooseAirline, RobotCheck,
    // Pressed: the flights are read for where the airline has the pilot now. NoAnswer: the page said nothing to the press.
    Reading, NoAnswer,
    // Known from that reading. Refused: unchanged, and the site gave a message.
    Done, NotDone, Refused,
    // Pressed, and nothing says what came of it.
    Unknown, NoAirport,
    // Nothing was pressed, and the flights are read again: the page is not where the pilot pressed for.
    OtherAirline, OpenedAnew, Elsewhere,
    // Nothing was pressed. NotPressed: all fitted, and the press never went to the page.
    NotPressed, AlreadyThere, NotOffered, Several, BookingOpen, NoButton, UnknownPage, NotLoaded, NotSaved, Limited, NoWindow,
    // The pilot reads the airline's notices in the window; wayPoint goes on by itself after it, before the press and after it.
    NoticesFirst,
}

/// <summary>What Fly says of the jumpseat.</summary>
public sealed record JumpseatView(JumpseatAt At, string Icao)
{
    /// <summary>The limit's words, where the airline has the pilot instead, or the site's own message. Held in memory only: never logged or stored.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Says { get; init; }
    /// <summary>wayPoint's own limit lets no jumpseat out before this.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Until { get; init; }
    /// <summary>With NoticesFirst: how many the pilot has to read; null when that is not known.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Notices { get; init; }
}

/// <summary>What the pilot pressed for, as Fly showed it.</summary>
/// <param name="From">Where the airline's flights list had them.</param>
/// <param name="Pilot">Their username at that airline, as read with the list; null: not readable, and then nothing is pressed.
/// Personal: for the page to compare, never logged, stored or shown.</param>
public sealed record JumpseatAsk(string Icao, string From, string? Pilot)
{
    public override string ToString() => Icao;
}

/// <summary>What is to be done after a look at the page.</summary>
public abstract record JumpseatNext
{
    public sealed record Nothing : JumpseatNext;
    public sealed record Act(string Command, int Document) : JumpseatNext;
    /// <summary>All fits: checked once more, written down and then pressed.</summary>
    public sealed record Press(JumpseatLook Look, int Document) : JumpseatNext;
    /// <summary>Open the start address again.</summary>
    public sealed record Reopen : JumpseatNext;
    /// <param name="Show">The window is for the pilot now.</param>
    public sealed record Stop(JumpseatAt At, bool Show = false) : JumpseatNext
    {
        /// <summary>Where the airline has the pilot instead.</summary>
        public string? Found { get; init; }
    }
    /// <summary>The page has answered the press, or not in time.</summary>
    /// <param name="Proof">Its message and its menu both name the asked airport.</param>
    public sealed record Answered(bool InTime, bool Proof, string? Message) : JumpseatNext;
}

/// <summary>One jumpseat as pure looks: it has no clock and no IO. Each act is made once, and after the press there is none.</summary>
public sealed class JumpseatSteps(JumpseatAsk ask, BookingLimits limits, AirlinePaths paths)
{
    private static readonly JumpseatNext Wait = new JumpseatNext.Nothing();

    private readonly string icao = ask.Icao;
    private string? _same;
    private DateTimeOffset _sameSince;
    private DateTimeOffset? _loadingSince, _robotSince, _answeredSince;
    private bool _anew, _checked, _boxed, _opened, _searched, _listed, _chosen;
    private DateTimeOffset _openedAt, _searchedAt;
    private string _searchMark = "";
    private IReadOnlyList<string> _before = [];
    private DateTimeOffset? _pressedAt;
    private bool _said, _menu;
    private string? _message;
    private int _refused;
    private readonly NoticesWait _notices = new(limits);
    private int? _unread;

    public JumpseatAt At { get; private set; } = JumpseatAt.Working;
    public int? Notices => At == JumpseatAt.NoticesFirst ? _unread : null;

    /// <summary>The last check before the press said no: the next look tells why.</summary>
    public void NotReady() => (_refused, _same) = (_refused + 1, null);

    /// <summary>Clicked, or nobody can tell.</summary>
    public void PressMade(DateTimeOffset now)
    {
        _pressedAt = now;
        _notices.Opened();
    }

    /// <param name="unread">The page did answer, and the airline's plugin can't tell what.</param>
    public JumpseatNext Look(JumpseatLook? look, Uri? address, int document, DateTimeOffset now, bool unread = false)
    {
        if (look is null || !look.Ready || address is null || look.Path != address.AbsolutePath || look.Host != address.Authority)
        {
            if (_pressedAt is not null) return After(null, now);
            // A notice the pilot opened may be no page that can be looked at.
            if (At == JumpseatAt.NoticesFirst && !_notices.Opening) return Wait;
            _loadingSince ??= now;
            (_same, _robotSince) = (null, null);
            return now - _loadingSince < limits.Load ? Wait : unread ? Strange : new JumpseatNext.Stop(JumpseatAt.NotLoaded);
        }
        _loadingSince = null;
        _notices.Seen((document, look.Origin, look.Path), look.Robot);
        var seen = string.Join('\n', document, look with { Messages = [] });
        if (seen != _same) (_same, _sameSince) = (seen, now);
        var still = now - _sameSince;
        if (_pressedAt is not null) return After(look, now);

        if (look.SignIn)
        {
            (_anew, At) = (true, JumpseatAt.SignedOut);
            return Wait;
        }
        if (look.Robot)
        {
            _robotSince ??= now;
            if (now - _robotSince >= limits.Robot) (_checked, At) = (true, JumpseatAt.RobotCheck);
            return Wait;
        }
        _robotSince = null;
        // The airline was switched elsewhere: whose pages these are is not known, and nothing is pressed.
        if (look.Changed) return new JumpseatNext.Stop(JumpseatAt.OtherAirline);
        var kind = paths.Kind(address);
        if (kind == BookingPageKind.AirlineChoice)
        {
            (_anew, At) = (true, JumpseatAt.ChooseAirline);
            return Wait;
        }
        if (NoticesFirst(look, kind == BookingPageKind.Routes, now) is { } notices) return notices;
        // Whose pages these are now is not what the pilot pressed for: the press is theirs to make again.
        if (_anew) return (kind == BookingPageKind.Routes || !SignInPages.Is(look.Path)) && still >= limits.AfterSignIn ? new JumpseatNext.Stop(JumpseatAt.OpenedAnew) : Wait;
        if (kind == BookingPageKind.Routes)
        {
            (_checked, At) = (false, JumpseatAt.Working);
            return Routes(look, document, now, still);
        }
        // Past the check and left somewhere else: the route list is opened once more.
        if (_checked)
        {
            if (SignInPages.Is(look.Path) || still < limits.AfterSignIn) return Wait;
            (_checked, At) = (false, JumpseatAt.Working);
            _notices.Opened();
            return new JumpseatNext.Reopen();
        }
        return still >= limits.Trouble ? Strange : Wait;
    }

    /// <returns>Null: none stand in the way of this page.</returns>
    private JumpseatNext? NoticesFirst(JumpseatLook look, bool through, DateTimeOffset now)
    {
        var waits = At == JumpseatAt.NoticesFirst;
        switch (_notices.Look(look.Notices, waits, through, now - _sameSince))
        {
            case NoticesWait.Then.GoOn:
                return null;
            case NoticesWait.Then.Reopen:
                return new JumpseatNext.Reopen();
            case NoticesWait.Then.Say:
                if (!waits || look.Notices is not { Reading: true }) _unread = look.Notices!.Unread;
                // The box is begun anew after them; the press is not one of these.
                (At, _checked, _boxed, _opened, _searched, _listed, _chosen) = (JumpseatAt.NoticesFirst, false, false, false, false, false, false);
                break;
        }
        return Wait;
    }

    private static JumpseatNext Strange => new JumpseatNext.Stop(JumpseatAt.UnknownPage, Show: true);

    private JumpseatNext Act(string what, JumpseatLook look, int document)
    {
        _same = null;
        return new JumpseatNext.Act(JumpseatCommand.Act(what, ask, look), document);
    }

    private JumpseatNext Routes(JumpseatLook look, int document, DateTimeOffset now, TimeSpan still)
    {
        if (!look.Same) return still >= limits.Settled ? new JumpseatNext.Stop(JumpseatAt.OtherAirline) : Wait;
        if (look.Booking) return still >= limits.Settled ? new JumpseatNext.Stop(JumpseatAt.BookingOpen) : Wait;
        if (!look.Box)
        {
            // Pressed and no box, or the box went away by itself.
            if (_boxed) return still >= limits.Trouble ? Strange : Wait;
            if (look.Buttons == 0) return still >= limits.Trouble ? new JumpseatNext.Stop(JumpseatAt.NoButton) : Wait;
            if (look.Buttons > 1) return still >= limits.Trouble ? Strange : Wait;
            if (still < limits.Settled) return Wait;
            _boxed = true;
            return Act("box", look, document);
        }
        if (look.At == icao) return still >= limits.Options ? new JumpseatNext.Stop(JumpseatAt.AlreadyThere) : Wait;
        if (look.At is { } at && at != ask.From) return still >= limits.Options ? new JumpseatNext.Stop(JumpseatAt.Elsewhere) { Found = at } : Wait;
        // While the list hangs open over the box its own words are not judged; before it opens and before the press all are.
        if (!_opened || _chosen)
        {
            if (!look.Known) return still >= limits.Trouble ? Strange : Wait;
            if (still < limits.Options) return Wait;
            if (look.Chosen == icao) return _refused < 3 ? new JumpseatNext.Press(look, document) : Strange;
            if (_chosen) return still >= limits.Trouble ? Strange : Wait;
            (_opened, _openedAt) = (true, now);
            return Act("open", look, document);
        }
        // The word of loading is an option of the list itself, and no airport.
        _listed |= look.Options > 0 && !look.Loading;
        if (!_searched)
        {
            // What is typed while the airports load is lost.
            if (look.Loading) return now - _openedAt >= limits.Load ? new JumpseatNext.Stop(JumpseatAt.NotLoaded) : Wait;
            if (!look.Search) return still >= limits.Trouble ? Strange : Wait;
            if (still < limits.Options) return Wait;
            (_searched, _searchedAt, _searchMark) = (true, now, look.Mark);
            return Act("search", look, document);
        }
        if (look.Loading) return now - _searchedAt >= limits.Load ? new JumpseatNext.Stop(JumpseatAt.NotLoaded) : Wait;
        if (look.Matches == 1)
        {
            if (still < limits.Options) return Wait;
            _chosen = true;
            return Act("choose", look, document);
        }
        if (still < limits.Settled) return Wait;
        if (look.Matches > 1) return new JumpseatNext.Stop(JumpseatAt.Several, Show: true);
        // Not offered only once the list has answered what was typed. One that never showed an airport, or stayed as it was, says nothing.
        if ((look.Mark == _searchMark || look.Options == 0) && now - _searchedAt < limits.Trouble) return Wait;
        return _listed && look.Mark != _searchMark ? new JumpseatNext.Stop(JumpseatAt.NotOffered) : Strange;
    }

    /// <summary>The look the press was decided on: what it said already is no answer.</summary>
    public void Pressing(JumpseatLook look) => _before = look.Messages;

    private JumpseatNext After(JumpseatLook? look, DateTimeOffset now)
    {
        if (look is null && At == JumpseatAt.NoticesFirst) return Wait;
        if (look is { SignIn: false, Robot: false })
        {
            if (NoticesFirst(look, through: true, now) is { } notices) return notices;
            // Its answer is waited for afresh, and nothing is opened.
            if (At == JumpseatAt.NoticesFirst) (At, _pressedAt) = (JumpseatAt.Working, now);
        }
        // Only the airline that was pressed for answers for it.
        if (look is { Same: true } && paths.Routes == look.Path.TrimEnd('/'))
        {
            _said |= look.Arrived == icao;
            _menu = look.Menu == icao;
            _message ??= look.Messages.FirstOrDefault(m => !_before.Contains(m));
            if (!look.Box && _said && _menu) return new JumpseatNext.Answered(true, true, null);
            if (_message is not null || (!look.Box && (_said || _menu))) _answeredSince ??= now;
        }
        if (_answeredSince is { } since && now - since >= limits.Settled) return new JumpseatNext.Answered(true, false, _message);
        return now - _pressedAt >= limits.Booked ? new JumpseatNext.Answered(false, false, _message) : Wait;
    }
}
