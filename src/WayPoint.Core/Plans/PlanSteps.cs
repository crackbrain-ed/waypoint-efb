namespace WayPoint.Core.Plans;

public sealed record PlanStepLimits
{
    public TimeSpan Load { get; init; } = TimeSpan.FromSeconds(60);
    /// <summary>The page fills route and alternate itself: it settles before the press.</summary>
    public TimeSpan Settled { get; init; } = TimeSpan.FromSeconds(3);
    public TimeSpan Trouble { get; init; } = TimeSpan.FromSeconds(10);
    public TimeSpan LostAfterSignIn { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan Briefing { get; init; } = TimeSpan.FromSeconds(90);
    /// <summary>A robot check that is still there after this is one for the pilot: some solve themselves.</summary>
    public TimeSpan Robot { get; init; } = TimeSpan.FromSeconds(5);
}

/// <summary>What is to be done after a look at the page.</summary>
public abstract record PlanNext
{
    public sealed record Nothing : PlanNext;
    public sealed record Press(IReadOnlyDictionary<string, string> Values, double Origin, int Document) : PlanNext;
    /// <summary>Open the start address again.</summary>
    public sealed record Reopen : PlanNext;
    public sealed record Finished : PlanNext;
}

/// <summary>The planner's steps in the window. Pure: it has no clock and no IO; each look comes with the time.</summary>
public sealed class PlanSteps
{
    private static readonly PlanNext Wait = new PlanNext.Nothing();

    private readonly Uri _start;
    private readonly IReadOnlyList<PlanField> _fields;
    private readonly PlanStepLimits _limits;
    private readonly string _made;
    private readonly IReadOnlyList<string> _signInHosts;
    /// <summary>wayPoint presses; without it the pilot does, and may change any field first.</summary>
    private bool _presses;
    // The document of a form the pilot could send, and the one these steps have left.
    private double? _form, _left;
    private bool _pressed;
    /// <summary>The press was made by these steps: nothing on the way to the briefing is judged.</summary>
    private bool _justPressed;
    private bool _refused;
    private DateTimeOffset? _pressedAt, _loadingSince, _lostSince, _sameSince, _robotSince;
    /// <summary>What was said before the robot check, for a document that is held by a trouble.</summary>
    private MakingStep? _beforeRobot;
    private bool _planningSeen, _signedOut, _reopened;
    private string? _same;
    /// <summary>The document a trouble was said in: wayPoint never presses there.</summary>
    private double? _held;
    /// <summary>The trouble said there.</summary>
    private MakingStep? _heldStep;

    /// <param name="made">How the path begins on which the site shows the plan that was made.</param>
    /// <param name="signInHosts">Where the site's sign-in leads.</param>
    public PlanSteps(Uri start, IReadOnlyList<PlanField> fields, bool pressed, string made, IReadOnlyList<string> signInHosts, PlanStepLimits? limits = null, bool presses = true)
    {
        (_made, _signInHosts) = (made, signInHosts);
        (_start, _fields, _pressed, _limits, _presses) = (start, fields, pressed, limits ?? new PlanStepLimits(), presses);
        Step = new(GoingOn);
    }

    /// <summary>What is said while nothing is in the way.</summary>
    private MakingAt GoingOn => _pressed ? MakingAt.Pressed : _presses ? MakingAt.Working : MakingAt.Yours;

    /// <summary>Where the job stands.</summary>
    public MakingStep Step { get; private set; }

    /// <summary>The click was made, or the press is used up: no other is ever asked for.</summary>
    public void PressMade(DateTimeOffset now, bool clicked)
    {
        (_pressed, _justPressed, _pressedAt, _same) = (true, true, now, null);
        Step = new(clicked ? MakingAt.Pressed : MakingAt.NoAnswer);
    }

    /// <summary>The press could not be recorded, or is not wanted.</summary>
    public void Refused(double origin)
    {
        (_pressed, _refused, _held) = (true, true, origin);
        // Stopped, so that the button shows the window: the pilot presses there.
        Step = new(MakingAt.NotRecorded);
    }

    /// <param name="shown">The window is on the screen for the pilot.</param>
    public PlanNext Look(PageLook? look, Uri? address, int document, DateTimeOffset now, bool shown = true)
    {
        if (look is null || !look.Ready || address is null)
        {
            _loadingSince ??= now;
            (_same, _lostSince, _robotSince) = (null, null, null);
            if (now - _loadingSince >= _limits.Load) Say(MakingAt.NoAnswer);
            return Wait;
        }
        _loadingSince = null;

        var here = SameOrigin(address);
        var planning = here && address.AbsolutePath == _start.AbsolutePath;
        var briefing = here && address.AbsolutePath.StartsWith(_made, StringComparison.Ordinal);
        if (briefing && _planningSeen) return new PlanNext.Finished();
        _planningSeen |= planning;
        // The form the pilot had before them is gone with no press of wayPoint's: they may have sent it.
        if (_form is { } form && form != look.Origin) _presses = false;

        if (look.SignIn || _signInHosts.Contains(address.Host))
        {
            _signedOut = true;
            (_same, _lostSince, _pressedAt) = (null, null, null);
            _justPressed = false;
            Say(MakingAt.SignedOut);
            return Wait;
        }

        if (look.Robot)
        {
            _robotSince ??= now;
            (_same, _lostSince) = (null, null);
            // After the press it is said only while the answer is still waited for.
            if (now - _robotSince >= _limits.Robot && (!_pressed || Step.At is MakingAt.Pressed or MakingAt.RobotCheck))
            {
                // Once it is gone, what follows is as after a sign-in.
                if (!_pressed) _signedOut = true;
                if (Step.At != MakingAt.RobotCheck) _beforeRobot = Step;
                Say(MakingAt.RobotCheck);
            }
            return Wait;
        }
        _robotSince = null;
        if (Step.At == MakingAt.RobotCheck)
        {
            if (_held == look.Origin && _beforeRobot is { } before) Step = before;
            else if (_pressed && !_refused)
            {
                Step = new(MakingAt.Pressed);
                if (_pressedAt is not null) _pressedAt = now;
            }
        }

        var differs = planning ? _fields.FirstOrDefault(f => look.Fields.GetValueOrDefault(f.Name) is { } v && !f.Matches(v)) : null;
        var present = planning ? _fields.Count(f => look.Fields.GetValueOrDefault(f.Name) is not null) : 0;
        var matching = planning && present == _fields.Count && differs is null;
        if (shown && present > 0 && look.Origin != _left) _form = look.Origin;

        // Signed in again, but not on the planning page as it was: the values were lost on the way.
        if (_signedOut && !matching && !briefing && !_reopened)
        {
            _lostSince ??= now;
            if (now - _lostSince < _limits.LostAfterSignIn) return Wait;
            (_reopened, _lostSince, _same, _form, _left) = (true, null, null, null, look.Origin);
            SayGoingOn();
            return new PlanNext.Reopen();
        }
        _lostSince = null;
        if (matching)
        {
            (_signedOut, _reopened) = (false, false);
            if (Step.At is MakingAt.SignedOut or MakingAt.RobotCheck) SayGoingOn();
        }

        if (_pressedAt is { } at && now - at >= _limits.Briefing) Say(MakingAt.NoAnswer);
        if (_justPressed && _pressedAt is not null) return Wait;

        var seen = string.Join('\n', _fields.Select(f => look.Fields.GetValueOrDefault(f.Name) ?? "\0"))
            + $"\n{look.Origin}\n{look.Buttons}\n{address.GetLeftPart(UriPartial.Path)}";
        if (seen != _same) (_same, _sameSince) = (seen, now);
        var unchanged = now - _sameSince!.Value;

        if (matching && look.Buttons == 1)
        {
            if (_held == look.Origin)
            {
                // A sign-in on the held page said something else since: the stop stands.
                if (_heldStep is { } stop) Step = stop;
                return Wait;
            }
            if (!_pressed)
            {
                Say(GoingOn);
                if (!_presses) return Wait;
                if (unchanged < _limits.Settled) return Wait;
                return new PlanNext.Press(_fields.ToDictionary(f => f.Name, f => look.Fields[f.Name]!), look.Origin, document);
            }
            // Pressed before this window was opened: the pilot presses, if it is still to be pressed.
            if (unchanged >= _limits.Trouble) Say(MakingAt.NoAnswer);
            return Wait;
        }

        // In a new document the stop is over; the press stays the pilot's.
        if (_held is { } held && held != look.Origin)
        {
            _held = null;
            // After a refused press what was said then stands: nothing was pressed.
            if (!_refused) Say(GoingOn);
        }
        // The pilot presses, so the page is theirs to change: no field is judged.
        if (planning && !_presses && !_pressed && _held is null)
        {
            Say(GoingOn);
            return Wait;
        }
        if (unchanged < _limits.Trouble) return Wait;

        if (planning && differs is not null)
            Trouble(look, new(MakingAt.Differs, differs.Label, differs.Sent, look.Fields[differs.Name]));
        else if (planning && present > 0 && present < _fields.Count)
            Trouble(look, new(MakingAt.Missing, _fields.First(f => look.Fields.GetValueOrDefault(f.Name) is null).Label));
        else if (matching) Trouble(look, new(MakingAt.NoButton));
        else Say(MakingAt.PageChanged);
        return Wait;
    }

    /// <summary>What the pilot had to do is done. A refused press says nothing: what was said then stands.</summary>
    private void SayGoingOn()
    {
        if (!_refused) Say(GoingOn);
    }

    private void Trouble(PageLook look, MakingStep step)
    {
        (_held, _presses) = (look.Origin, false);
        Step = _heldStep = step;
    }

    private void Say(MakingAt at)
    {
        if (Step.At != at) Step = new(at);
    }

    private bool SameOrigin(Uri address) => address.Scheme == _start.Scheme && address.Host == _start.Host && address.Port == _start.Port;
}
