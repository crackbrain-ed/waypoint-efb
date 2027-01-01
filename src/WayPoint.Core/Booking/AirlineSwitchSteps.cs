using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Booking.Lists;

/// <summary>What is to be done after a look in a switch.</summary>
public abstract record SwitchNext
{
    public sealed record Nothing : SwitchNext;
    public sealed record Go(Uri To) : SwitchNext;
    /// <summary>The one press of the switch.</summary>
    /// <param name="Name">Of the airline, as the page showed it.</param>
    public sealed record Act(string Command, int Document, string Name) : SwitchNext;
    public sealed record Done(AirlineSwitchAt At) : SwitchNext;
}

/// <summary>
/// One switch of the airline, as pure looks: the route list first (whose username, and no booking open), then the choice page,
/// read again, then one press on the picked card's own button, and the header after it. Pressed once at most, never again.
/// </summary>
/// <param name="picked">The airline as it was shown to the pilot: its id, name and code. Its username is not used.</param>
/// <param name="routes">The route list of the airline's site.</param>
/// <param name="choice">Its choice page.</param>
public sealed class AirlineSwitchSteps(AirlineCard picked, Uri routes, Uri choice, BookingLimits limits)
{
    private static readonly SwitchNext Wait = new SwitchNext.Nothing();

    /// <summary>What the paths of the airline's own pages begin with: the choice page is not among them.</summary>
    private readonly string _home = routes.AbsolutePath[..(routes.AbsolutePath.IndexOf('/', 1) is var end and > 0 ? end : routes.AbsolutePath.Length)];

    private enum Stage { Routes, Choice, Pressed }

    private Stage _stage = Stage.Routes;
    private DateTimeOffset? _since;
    private int _document;
    private string? _same;
    private DateTimeOffset _sameSince;
    private int _changes;
    private int? _changedDocument;
    /// <summary>The header's username before the press, and the picked card's. Personal: in memory only.</summary>
    private string? _before, _picked;

    /// <summary>The press was made, or nobody can tell that it was not.</summary>
    public bool Pressed { get; private set; }

    /// <summary>Notices stood before the route list: whether a booking is open could not be looked at there.</summary>
    public bool BookingNotLooked { get; private set; }

    /// <summary>The picked airline's name, as it was shown.</summary>
    public string Name => picked.Name;

    public SwitchNext Look(AirlineLook? look, Uri? address, int document, DateTimeOffset now)
    {
        var since = _since ??= now;
        var valid = look is { Ready: true } && address is not null && look.Path == address.AbsolutePath;
        if (valid && look!.Changed && !look.SignIn) return Changed(document, now);
        switch (_stage)
        {
            case Stage.Routes:
            {
                if (!valid) return now - since >= limits.Load ? Over(AirlineSwitchAt.NoAnswer) : Wait;
                if (look!.SignIn) return Over(AirlineSwitchAt.SignedOut);
                var kind = look.Page;
                // The site has the pilot at no airline: the first choice is the pilot's own, in the window.
                if (kind == AirlinePage.Choice) return Over(AirlineSwitchAt.ChooseInWindow);
                var seen = string.Join('\n', document, look.Path, look.Mark, look.ListRead, look.BookingOpen, look.Robot, look.Notices);
                if (seen != _same) (_same, _sameSince) = (seen, now);
                var still = now - _sameSince;
                // Whether a booking is open is read on the route list alone, once it settled.
                var notices = !look.Robot && look.Rows.Count == 0 && look.Notices?.InTheWay(otherAsked: true) == true;
                if (!notices && (kind != AirlinePage.Flights || !look.ListRead || look.Robot))
                    return now - since >= limits.Trouble && still >= limits.Trouble ? Over(AirlineSwitchAt.BookingUnknown) : Wait;
                if (still < limits.Settled) return Wait;
                if (look.BookingOpen) return Over(AirlineSwitchAt.BookingOpen);
                (_before, BookingNotLooked) = (look.Pilot, notices);
                (_stage, _since, _document) = (Stage.Choice, now, document);
                return new SwitchNext.Go(choice);
            }
            case Stage.Choice:
            {
                if (!valid || document == _document) return now - since >= limits.Trouble ? Over(AirlineSwitchAt.Unreadable) : Wait;
                if (look!.Page != AirlinePage.Choice)
                    return look!.SignIn ? Over(AirlineSwitchAt.SignedOut) : Over(AirlineSwitchAt.Unreadable);
                if (look.Airlines is not { } cards) return Over(AirlineSwitchAt.Unreadable);
                var found = cards.Where(c => c.Id == picked.Id).ToList();
                if (found is not [var card] || card.Name != picked.Name || card.Prefix != picked.Prefix) return Over(AirlineSwitchAt.NotListed);
                _picked = card.Pilot;
                if (_before is not null && string.Equals(_before, card.Pilot, StringComparison.OrdinalIgnoreCase)) return Over(AirlineSwitchAt.Already);
                (Pressed, _stage, _since, _document) = (true, Stage.Pressed, now, document);
                return new SwitchNext.Act(AirlineCommand.Pick(card, look.Origin, look.Path), document, card.Name);
            }
            default:
            {
                // The page that came after the press says whose it is in its header.
                if (valid && document != _document && look!.Path.StartsWith(_home, StringComparison.Ordinal) && look.Pilot is { } header)
                    return Over(string.Equals(header, _picked, StringComparison.OrdinalIgnoreCase) ? AirlineSwitchAt.Done : AirlineSwitchAt.NotConfirmed);
                return now - since >= limits.Trouble ? Over(AirlineSwitchAt.NotConfirmed) : Wait;
            }
        }
    }

    /// <summary>What the page said to the press: not clicked ends it with nothing pressed.</summary>
    public SwitchNext Acted(bool? clicked)
    {
        if (clicked != false) return Wait;
        Pressed = false;
        return Over(AirlineSwitchAt.NotListed);
    }

    /// <summary>The press never went to the page, so nothing was pressed.</summary>
    public SwitchNext NotMade()
    {
        Pressed = false;
        return Over(AirlineSwitchAt.NotPressed);
    }

    /// <summary>The "Virtual Airline Changed" page: to the route list, twice at most. Before the press all is checked again.</summary>
    private SwitchNext Changed(int document, DateTimeOffset now)
    {
        if (document == _changedDocument) return Wait;
        _changedDocument = document;
        if (++_changes > AirlineListSteps.MostChanges) return Over(Pressed ? AirlineSwitchAt.NotConfirmed : AirlineSwitchAt.Unreadable);
        if (!Pressed) (_stage, _same, _before, BookingNotLooked) = (Stage.Routes, null, null, false);
        (_since, _document) = (now, document);
        return new SwitchNext.Go(routes);
    }

    private static SwitchNext Over(AirlineSwitchAt at) => new SwitchNext.Done(at);
}
