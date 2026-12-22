using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Session;

/// <summary>The session's side of a plan made in wayPoint's own window.</summary>
public sealed partial class FlightSession
{
    /// <summary>The step of the window's job and whose it is. In memory only, and it survives the flight being held anew.</summary>
    private (string FlightId, MakingStep Step)? _making;

    /// <summary>
    /// Whether this flight still wants its plan made in the window. The flight id is compared and not the generation:
    /// loading the aircraft after Start raises the generation and must not close the window.
    /// </summary>
    public bool WindowWanted(string id) =>
        _flight is { Status: FlightStatus.Open } flight && flight.Id == id && !_rowsUnread && _plan is { } plan && plan.FlightId == id
        && plan.StateOf(AskId.MakePlan) == "open" && !Tools.Airline(plan.Start.Scenario) && _planner.Making is { InWindow: true } && Settings.SimBriefInWindow && Settings.SimBrief is not null;

    /// <summary>
    /// An open flight whose plan is still to come from the pilot's browser: generated at the planner, or made by the airline with
    /// the booking the pilot makes there.
    /// </summary>
    public bool PlanInBrowser(string id) =>
        _flight is { Status: FlightStatus.Open } flight && flight.Id == id && _plan is { } plan && plan.FlightId == id
        && plan.StateOf(AskId.MakePlan) == "open" && !(Tools.Airline(plan.Start.Scenario) && Settings.BookForMe) && Settings.SimBrief is not null;

    /// <summary>The job for the window; null when the pilot chose their browser, the plan is the airline's or none is wanted.</summary>
    public PlanJob? PlanJobFor(string id, IPlanJobTold told)
    {
        if (!WindowWanted(id) || _plan is not { } plan || _flight is not { } flight || _planner.Making is not { } making) return null;
        plan.PageOpened();
        var sent = making.Sent(ValuesOf(flight), plan.StaticId, flight.State.Pick?.Airframe);
        return new(id, making.AddressOf(sent), sent, plan.Pressed, told, Settings.MakePlan) { On = making };
    }

    /// <summary>
    /// The one press of a Start: true only once it is in the file. A save that fails leaves the flight marked as pressed,
    /// which is wrong towards not pressing.
    /// </summary>
    public bool MayPress(string id, DateTimeOffset now)
    {
        if (!WindowWanted(id) || _plan is not { Pressed: false } plan) return false;
        // Switched off since the window opened: the press is the pilot's.
        if (!Settings.MakePlan)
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
        if (!_recorder.Failed) return true;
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
        MakingOf(id) is { At: not (MakingAt.Closed or MakingAt.NoRuntime or MakingAt.NotFound or MakingAt.Reading or MakingAt.Limited) };
}
