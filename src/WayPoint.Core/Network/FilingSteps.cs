using System.Collections.Immutable;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Network;

/// <summary>Where the filing stands. Never stored.</summary>
public enum FilingAt
{
    // wayPoint works.
    Checking, Working, Pressed,
    // Waits for the pilot, then goes on.
    SignedOut, RobotCheck,
    // Stopped before a window; Unread, Checking and StillConnected (its Label is the callsign) go on by themselves with the feed.
    OtherFiling, ChecksDiffer, NoText, TextDiffers, Unread, StillConnected,
    // Stopped.
    Differs, Missing, PageError, NoButton, ButtonOff, PageChanged,
    NoAnswer, NoLongerFits, Moved, NotRecorded, Closed, NoRuntime, CantTell,
    // wayPoint's own limit: Shown says when it may again.
    Limited,
}

/// <param name="Shown">What the page or the link showed. It is held in memory only: never logged or stored.</param>
/// <param name="Until">On <see cref="FilingAt.Limited"/>: from then on wayPoint files by itself. Null when it will not.</param>
public sealed record FilingStep(FilingAt At, string? Label = null, string? Sent = null, string? Shown = null, DateTimeOffset? Until = null)
{
    /// <summary>On <see cref="FilingAt.Unread"/>: the network answered, and the pilot is not in it.</summary>
    public bool NotShown { get; init; }
    public bool Works => At is FilingAt.Checking or FilingAt.Working or FilingAt.Pressed;
    /// <summary>The pilot has something to do on the page, after which wayPoint goes on by itself.</summary>
    public bool Waits => At is FilingAt.SignedOut or FilingAt.RobotCheck;
}

/// <param name="Address">The plan's filing link, as <see cref="NetworkFiling.AddressOf"/> gave it.</param>
/// <param name="Text">The flight plan inside the link; null only for a job that looks only.</param>
/// <param name="LookOnly">The window is shown, no script runs and nothing is pressed.</param>
/// <param name="Filed">Every value the form is to hold, from the plan: the form's further fields are compared with it.</param>
public sealed record FilingJob(string FlightId, string PlanId, Uri Address, FilingText? Text, bool LookOnly, IFilingJobTold Told,
    FiledValues? Filed = null)
{
    /// <summary>The network of the job's flight: what happens on the page is that one's alone.</summary>
    public required NetworkFiling On { get; init; }
}

/// <summary>What a job tells its flight. Every call returns at once.</summary>
public interface IFilingJobTold
{
    void Step(FilingStep step);
    /// <summary>True only after the press is in the file. What it was judged by may go later: then <see cref="IFilingHandOver.TakeBack"/> is called.</summary>
    Task<bool> MayPressAsync();
    /// <summary>The pilot's switch, asked once more before the plugin is. Any thread.</summary>
    bool SwitchedOn { get; }
    /// <summary>This wayPoint acts. While it doesn't, nothing is done in the window, which stays as it is. Any thread.</summary>
    bool MayAct => true;
    void NoWindow();
}

public interface IFilingHandOver
{
    /// <summary>Opens or fronts wayPoint's window for the job. Returns at once.</summary>
    void File(FilingJob job);

    /// <summary>Nobody waits for the filing any more.</summary>
    void Stop();

    /// <summary>
    /// The press is the pilot's now, and the window stays. True: one was asked for and is not made, also when the flight said yes
    /// to it. False: none was asked for, or it was handed to the page already.
    /// </summary>
    bool TakeBack();

    /// <summary>A job is running.</summary>
    bool Busy { get; }
    /// <summary>A press or wayPoint's own way to it is under way: the window does not merely wait for the pilot.</summary>
    bool Works => Busy;
}

public sealed record FilingLimits
{
    public TimeSpan Load { get; init; } = TimeSpan.FromSeconds(60);
    public TimeSpan Settled { get; init; } = TimeSpan.FromSeconds(3);
    public TimeSpan Trouble { get; init; } = TimeSpan.FromSeconds(10);
    public TimeSpan LostAfterSignIn { get; init; } = TimeSpan.FromSeconds(5);
    /// <summary>A site's check took 4 to 11 s to pass by itself (19 Dec 2026); the pilot is called only after this.</summary>
    public TimeSpan Robot { get; init; } = TimeSpan.FromSeconds(20);
    /// <summary>How long after the press the feed has to show the filing.</summary>
    public TimeSpan Confirm { get; init; } = TimeSpan.FromMinutes(3);
}

public abstract record FilingNext
{
    public sealed record Nothing : FilingNext;
    public sealed record Press(IReadOnlyDictionary<string, string> Values, double Origin, int Document) : FilingNext;
    /// <summary>Open the start address again; after the press without the plan's values.</summary>
    public sealed record Reopen : FilingNext;
}

/// <summary>The filing page's steps in the window. Pure: it has no clock and no IO; each look comes with the time.</summary>
/// <param name="signInHosts">Where the network signs the pilot in, besides its own pages.</param>
public sealed class FilingSteps(Uri start, FilingText text, FilingLimits? limits = null, FiledValues? filed = null, IReadOnlyList<string>? signInHosts = null)
{
    /// <summary>The site's security check stands before the page; nothing on it is read.</summary>
    public static FilingLook Checking { get; } = new(true, false, true, 0, 0, 0, 0, ImmutableDictionary<string, string?>.Empty);

    private const int Longest = 40;
    private static readonly FilingNext Wait = new FilingNext.Nothing();

    private readonly FilingLimits _limits = limits ?? new FilingLimits();
    private DateTimeOffset? _pressedAt, _loadingSince, _lostSince, _sameSince, _robotSince;
    // Over: the press is the pilot's for good, also on a form opened again: they may have sent the one before.
    private bool _signedOut, _reopened, _over, _openedAfterPress;
    private string? _same;
    // The document of a form the pilot could send, and the one these steps have left.
    private double? _form, _left;

    public FilingStep Step { get; private set; } = new(FilingAt.Working);

    public bool MayPress => !_over && _pressedAt is null;

    /// <summary>The click was made, or the press is used up: no other is ever asked for.</summary>
    public void PressMade(DateTimeOffset now)
    {
        _pressedAt = now;
        Step = new(FilingAt.Pressed);
    }

    /// <summary>The press is used up, and nothing went to the page: whether a plan is filed, only the feed tells. No other is asked for.</summary>
    public void NotMade()
    {
        _over = true;
        Step = new(FilingAt.CantTell);
    }

    /// <summary>The flight refused the press and has said why.</summary>
    public void Refused()
    {
        _over = true;
        Step = new(FilingAt.NoLongerFits);
    }

    /// <param name="expired">How often the site answered since the press that its page has expired.</param>
    public FilingNext Look(FilingLook? look, Uri? address, int document, DateTimeOffset now, bool shown = true, int expired = 0)
    {
        if (_pressedAt is { } pressed) return AfterPress(look, address, pressed, now, expired);
        if (_over) return Wait;
        if (look is null || !look.Ready || address is null)
        {
            _loadingSince ??= now;
            (_same, _lostSince, _robotSince) = (null, null, null);
            if (now - _loadingSince >= _limits.Load) Say(FilingAt.NoAnswer);
            return Wait;
        }
        _loadingSince = null;
        // The form the pilot had before them is gone with no press of wayPoint's: they may have sent it.
        if (_form is { } form && form != look.Origin)
        {
            NotMade();
            return Wait;
        }

        if (look.SignIn || signInHosts?.Contains(address.Host) == true)
        {
            _signedOut = true;
            (_same, _lostSince) = (null, null);
            Say(FilingAt.SignedOut);
            return Wait;
        }
        if (look.Robot)
        {
            _robotSince ??= now;
            (_same, _lostSince) = (null, null);
            if (now - _robotSince >= _limits.Robot)
            {
                _signedOut = true;
                Say(FilingAt.RobotCheck);
            }
            return Wait;
        }
        _robotSince = null;

        var here = Same(address, start) && address.AbsolutePath == start.AbsolutePath;
        var values = here ? look.Fields : ImmutableDictionary<string, string?>.Empty;
        var missing = FilingFields.Required.Where(f => values.GetValueOrDefault(f.Key) is null).ToList();
        var differs = FilingFields.Required.FirstOrDefault(f => values.GetValueOrDefault(f.Key) is { } v && !Agrees(f.Key, v, Expected(f.Key)));
        // A further field the page has is compared too; one it lacks, or the plan has no value for, is not demanded.
        if (differs is null)
            differs = FilingFields.More.FirstOrDefault(f => values.GetValueOrDefault(f.Key) is { } v && Planned(f.Key) is { } p && !Agrees(f.Key, v, p));
        var matching = missing.Count == 0 && differs is null;
        if (shown && missing.Count < FilingFields.Required.Count && look.Origin != _left) _form = look.Origin;

        // Still signing in (a code, a forgotten password): never taken away from it.
        if (_signedOut && !matching && SignInPages.Is(address, look.SignIn, signInHosts))
        {
            _lostSince = null;
            return Wait;
        }
        // Signed in again, but not on the form as it was: the values were lost on the way.
        if (_signedOut && !matching && !_reopened)
        {
            _lostSince ??= now;
            if (now - _lostSince < _limits.LostAfterSignIn) return Wait;
            (_reopened, _lostSince, _same, _form, _left) = (true, null, null, null, look.Origin);
            Say(FilingAt.Working);
            return new FilingNext.Reopen();
        }
        _lostSince = null;
        if (matching) (_signedOut, _reopened) = (false, false);
        if (Step.Waits) Say(FilingAt.Working);

        var seen = string.Join('\n', FilingFields.All.Select(f => values.GetValueOrDefault(f.Key) ?? "\0"))
            + $"\n{look.Origin}\n{look.Errors}\n{look.Buttons}\n{look.Usable}\n{address.GetLeftPart(UriPartial.Path)}";
        if (seen != _same) (_same, _sameSince) = (seen, now);
        var unchanged = now - _sameSince!.Value;

        if (matching && look is { Errors: 0, Buttons: 1, Usable: 1 })
        {
            Say(FilingAt.Working);
            if (unchanged < _limits.Settled) return Wait;
            return new FilingNext.Press(values.Where(v => v.Value is not null).ToDictionary(v => v.Key, v => v.Value!), look.Origin, document);
        }
        if (unchanged < _limits.Trouble) return Wait;

        if (missing.Count == FilingFields.Required.Count) Say(FilingAt.PageChanged);
        else if (look.Errors > 0) Trouble(new(FilingAt.PageError));
        else if (differs is not null) Trouble(new(FilingAt.Differs, differs.Name, Cut(Planned(differs.Key) ?? ""), Cut(values[differs.Key]!)));
        else if (missing.Count > 0) Trouble(new(FilingAt.Missing, missing[0].Name));
        else if (look.Buttons != 1) Trouble(new(FilingAt.NoButton));
        else Trouble(new(FilingAt.ButtonOff));
        return Wait;
    }

    /// <summary>Never a press: an expired page may be the answer to a form sent twice, so only the network tells whether the plan is filed.</summary>
    private FilingNext AfterPress(FilingLook? look, Uri? address, DateTimeOffset pressed, DateTimeOffset now, int expired)
    {
        if (expired > 0 && !_openedAfterPress)
        {
            _openedAfterPress = true;
            return new FilingNext.Reopen();
        }
        var session = look is null or { Robot: true } || address is null ? null : Session(look, address, start, signInHosts);
        if (session == SessionState.SignedOut) Say(FilingAt.SignedOut);
        // A page of the site that is no sign-in may only be passing between two that are.
        var elsewhere = Step.At == FilingAt.SignedOut && session is null && look is { Ready: true, Robot: false } && address is not null;
        _lostSince = elsewhere ? _lostSince ?? now : null;
        var landed = now - _lostSince >= _limits.LostAfterSignIn;
        if (session != SessionState.SignedOut && (Step.At != FilingAt.SignedOut || session == SessionState.SignedIn || landed))
            Say(landed || Step.At == FilingAt.CantTell || now - pressed >= _limits.Confirm || expired > 1 ? FilingAt.CantTell : FilingAt.Pressed);
        return Wait;
    }

    /// <summary>What the plan means the field to hold: the eight from the link, the further ones from <see cref="FiledValues"/>.</summary>
    private string? Planned(string field) => FilingFields.Required.Any(f => f.Key == field) ? Expected(field)
        : filed?.Fields.GetValueOrDefault(field);

    private string Expected(string field) => field switch
    {
        "callsign" => text.Callsign,
        "type" => text.Type,
        "departure" => text.Departure,
        "destination" => text.Destination,
        "alternate" => text.Alternate ?? "",
        "level" => text.Level,
        "offBlock" => text.OffBlock,
        _ => text.Route,
    };

    /// <summary>The form has the level in feet and the speed in knots, as plain numbers: F350 is 35000 and N0450 is 450 there.</summary>
    private static bool Agrees(string field, string shown, string planned) => Equal(shown, planned) || field switch
    {
        "level" => planned is ['F' or 'A', .. var hundreds] && int.TryParse(hundreds, out var h) && Equal(shown, $"{h * 100}"),
        "speed" => planned is ['N', .. var knots] && int.TryParse(knots, out var k) && Equal(shown, $"{k}"),
        _ => false,
    };

    /// <summary>Trimmed, runs of white space as one space, case ignored. Nothing else.</summary>
    private static bool Equal(string a, string b) => Spaced(a).Equals(Spaced(b), StringComparison.OrdinalIgnoreCase);

    private static string Spaced(string value) => string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Cut(string value)
    {
        var clean = new string(Spaced(value).Where(c => !char.IsControl(c)).ToArray());
        return clean.Length <= Longest ? clean : clean[..(Longest - 1)] + "…";
    }

    /// <summary>What a look says about the pilot's session; null when it says nothing. The button may be disabled.</summary>
    public static SessionState? Session(FilingLook look, Uri address, Uri start, IReadOnlyList<string>? signInHosts = null)
    {
        if (!look.Ready) return null;
        // A challenge (Cloudflare's, before the site's own page) needs the pilot: it is a sign-in to be done, in the window.
        if (look.SignIn || look.Robot || SignInPages.Is(address, hosts: signInHosts)) return SessionState.SignedOut;
        return Same(address, start) && address.AbsolutePath == start.AbsolutePath && look.Buttons > 0 ? SessionState.SignedIn : null;
    }

    private void Trouble(FilingStep step) => (_over, Step) = (true, step);

    private void Say(FilingAt at)
    {
        if (Step.At != at) Step = new(at);
    }

    private static bool Same(Uri a, Uri b) => a.Scheme == b.Scheme && a.Host == b.Host && a.Port == b.Port;
}
