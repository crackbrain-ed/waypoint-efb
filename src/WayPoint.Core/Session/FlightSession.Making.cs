using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Session;

/// <summary>The session's side of a plan made in wayPoint's own window.</summary>
public sealed partial class FlightSession
{
    /// <summary>The step of the window's job and whose it is. In memory only, and it survives the flight being held anew.</summary>
    private (string FlightId, MakingStep Step)? _making;
    /// <summary>The flight whose one press never went to the page, taken back or for any other reason: it is the pilot's from then on.</summary>
    private string? _pressGivenBack;
    /// <summary>The flight whose press was allowed in this run. Of one that is only in the file nobody knows whether it went out.</summary>
    private string? _pressedInThisRun;

    /// <summary>
    /// Whether this flight still wants its plan made in the window. The flight id is compared and not the generation:
    /// loading the aircraft after Start raises the generation and must not close the window.
    /// </summary>
    public bool WindowWanted(string id) =>
        _flight is { Status: FlightStatus.Open } flight && flight.Id == id && !_rowsUnread && _plan is { } plan && plan.FlightId == id
        && plan.StateOf(AskId.MakePlan) == "open" && !On.Booked && Planner.Making is { InWindow: true }
        && Its(On.Planner) is var its && !its.On(Plugins.Contracts.SettingUse.InBrowser) && its.Pilot is not null
        // Of one that is switched off only the page that has wayPoint's press stays, for its answer.
        && (!KeptOut(On.Planner) || PressMade(id));

    /// <summary>
    /// An open flight whose plan is still to come from the pilot's browser: generated at the planner, or made by the airline with
    /// the booking the pilot makes there.
    /// </summary>
    public bool PlanInBrowser(string id) =>
        _flight is { Status: FlightStatus.Open } flight && flight.Id == id && _plan is { } plan && plan.FlightId == id
        && plan.StateOf(AskId.MakePlan) == "open" && !BooksForMe && Its(On.Planner).Pilot is not null && !KeptOut(On.Planner);

    /// <summary>wayPoint makes the plan at the flight's planner.</summary>
    private bool MakesPlan => Does(On.Planner, Plugins.Contracts.SettingUse.MakePlan);

    /// <summary>The job for the window; null when the pilot chose their browser, the plan is the airline's or none is wanted.</summary>
    public PlanJob? PlanJobFor(string id, IPlanJobTold told)
    {
        if (!WindowWanted(id) || KeptOut(On.Planner) || _plan is not { } plan || _flight is not { } flight || Planner.Making is not { } making) return null;
        plan.PageOpened();
        var sent = making.Sent(ValuesOf(flight), plan.StaticId, flight.State.Pick?.Airframe);
        var givenBack = _pressGivenBack == id;
        return new(id, making.AddressOf(sent), sent, plan.Pressed && !givenBack, told, MakesPlan && !givenBack) { On = making };
    }

    /// <summary>The window's form still holds this flight: what it was filled in with, judged again.</summary>
    public bool StillPlans(PlanJob job) =>
        WindowWanted(job.FlightId) && _plan is { } plan && _flight is { } flight && Planner.Making is { } making && making.Plugin == job.On.Plugin
        && PlanMaking.StillHolds(job.Fields, making.Sent(ValuesOf(flight), plan.StaticId, flight.State.Pick?.Airframe));

    /// <summary>The one press is in the file: made, or allowed and still to go to the page.</summary>
    public bool PlanPressed(string id) => _plan is { Pressed: true } plan && plan.FlightId == id;

    /// <summary>The press was allowed and is not made: it never went to the page, known for certain. It is not allowed a second time.</summary>
    public void PressGivenBack(string id)
    {
        if (PlanPressed(id)) _pressGivenBack = id;
    }

    /// <summary>A plan may be there by a press of wayPoint's.</summary>
    public bool PressMade(string id) => PlanPressed(id) && _pressGivenBack != id;

    /// <summary>
    /// The one press of a Start: true only once it is in the file. A save that fails leaves the flight marked as pressed,
    /// which is wrong towards not pressing.
    /// </summary>
    public bool MayPress(string id, DateTimeOffset now)
    {
        if (!WindowWanted(id) || _plan is not { Pressed: false } plan) return false;
        // Switched off since the window opened: the press is the pilot's.
        if (!MakesPlan)
        {
            Making(id, new(MakingAt.Yours));
            return false;
        }
        if (_recorder.Store is ReopeningStore { IsOpen: false } || (_recorder.Failed && !_recorder.Flush(now)))
        {
            Making(id, new(MakingAt.NotRecorded));
            return false;
        }
        Apply(plan.Press(now), now);
        _pressedInThisRun = id;
        if (!_recorder.Failed) return true;
        PressGivenBack(id);
        Making(id, new(MakingAt.NotRecorded));
        return false;
    }

    public void Making(string id, MakingStep step)
    {
        if (WindowWanted(id)) _making = (id, step);
    }

    /// <summary>Nothing is said of a job that is over.</summary>
    public void DropMaking() => _making = null;

    public MakingStep? MakingOf(string id) => _making is { } m && m.FlightId == id && WindowWanted(id) ? m.Step : null;

    /// <summary>Whether this flight's window is open, as far as its last step says.</summary>
    public bool WindowUp(string id) =>
        MakingOf(id) is { At: not (MakingAt.Closed or MakingAt.NoRuntime or MakingAt.NotFound or MakingAt.Reading or MakingAt.Limited or MakingAt.Changed or MakingAt.InBrowser) };
}
