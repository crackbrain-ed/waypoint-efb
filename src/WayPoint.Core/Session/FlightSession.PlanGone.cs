using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;

namespace WayPoint.Core.Session;

/// <summary>Kept with the flight from when the network's live list had its plan. Without that, a plan that is not there may only not show yet.</summary>
/// <param name="PlanId">Another plan begins anew.</param>
/// <param name="GoneAt">By the network's clock: no filing made before counts, until it shows again.</param>
/// <param name="Again">wayPoint pressed once more, after "File it again".</param>
public sealed record PlanStanding(string PlanId, DateTimeOffset? GoneAt = null, bool Again = false);

/// <summary>GoOn: "Go on without it".</summary>
public enum PlanGonePress { FileAgain, FileMyself, GoOn }

public sealed record PlanGoneView(IReadOnlyList<PlanGonePress> Presses);

/// <summary>Whether the flight's plan is still on the network, at the gate and before the pilot connects. wayPoint files it again on a press and never by itself.</summary>
public sealed partial class FlightSession
{
    /// <summary>"File it again" was pressed, and the filing not yet. In memory: a restart drops the press and asks again.</summary>
    private string? _filesAgain;

    /// <summary>The filing record as it counts now. With "File it again" the one in the file is the gone filing's, and stays there until the new press.</summary>
    private FilingRecord? FilingOf(StoredFlight? flight) =>
        flight is not null && _filesAgain == flight.Id && flight.State.PlanStanding is { } said ? new(said.PlanId, null) : flight?.State.Filing;

    private static PlanStanding? StandingOf(StoredFlight flight, PlanFlow plan) =>
        flight.State.PlanStanding is { } said && said.PlanId == plan.Picked?.RequestId ? said : null;

    private void TellGone(StoredFlight flight, PlanFlow plan)
    {
        var said = StandingOf(flight, plan);
        plan.FilingGoneAt = said?.GoneAt;
        if (_network is { } network && network.FlightId == flight.Id) network.GoneAt = said?.GoneAt;
        if (said?.GoneAt is not null && (said.Again || _filesAgain == flight.Id)) plan.FileAgain();
    }

    private bool ConnectedInClient => _link is ClientState.Connected { Type: not null };

    private bool MayLoseIt(StoredFlight flight, PlanFlow plan) => flight is { Status: FlightStatus.Open, State.MovedUnseen: false } && BeforeOffBlocks(flight) && !_rowsUnread && !HeldForReport
        && plan.StateOf(AskId.SubmitFiling) == "seen" && !ConnectedInClient && !KeptOut(On.Network);

    /// <summary>The pilot is asked.</summary>
    private bool PlanGone(StoredFlight flight) => Plan is { } plan && MayLoseIt(flight, plan) && StandingOf(flight, plan) is { GoneAt: not null, Again: false };

    private void EndPlanStanding(StoredFlight flight, PlanStanding? now)
    {
        (flight.State.PlanStanding, _filesAgain) = (now, null);
        _recorder.Touch();
    }

    /// <summary>After each feed that was read.</summary>
    private void FollowPlanStanding(NetworkFlow network, DateTimeOffset now)
    {
        if (_rowsUnread || _flight is not { } flight || Plan is not { Picked: { } picked } plan) return;
        if (ConnectedInClient) network.MissesAnew();
        var (said, shows, here) = (StandingOf(flight, plan), network.Shows(picked), ConnectedInClient || (network.OnlineNow(now) && !OfBefore(network)));
        if (said?.GoneAt is not null)
        {
            var files = said.Again || _filesAgain == flight.Id;
            if (shows || (here && !files) || (files && network.FiledFor(picked) is not null)) EndPlanStanding(flight, shows ? new(picked.RequestId) : null);
        }
        else if (said is null ? shows : network.MissingAt is not null && !network.WasOnline && MayLoseIt(flight, plan))
        {
            // What the pilot opened for the filing that is gone says nothing of the next one.
            if (said is not null)
            {
                _filingByHand = null;
                _log?.Invoke($"{OnNetwork.Names.Network} no longer shows the flight plan.");
            }
            EndPlanStanding(flight, new(picked.RequestId, said is null ? null : network.MissingAt));
        }
    }

    private PlanGoneView? PlanGoneNow(StoredFlight flight)
    {
        if (!PlanGone(flight)) return null;
        List<PlanGonePress> presses = [];
        if (MayFileAnew(flight)) presses.Add(PlanGonePress.FileAgain);
        if (FiledOnBooking ? AirlineAt is not null : OnNetwork.Filing?.AddressOf(Plan!.Picked) is not null) presses.Add(PlanGonePress.FileMyself);
        return new([.. presses, PlanGonePress.GoOn]);
    }

    private bool MayFileAnew(StoredFlight flight) => PlanGone(flight) && !ActsHeld && FilesForMe && AwayOf(flight) is null && _filingByHand != flight.Id
        && !(_filing is { Step.At: FilingAt.NoRuntime } held && held.FlightId == flight.Id);

    /// <summary>"File it again": the built filing goes once more. It looks at a feed read after this, and files nothing when the plan is there.</summary>
    public CommandResult FileAgain(string id, DateTimeOffset now)
    {
        if (_flight is not { } flight || flight.Id != id) return CommandResult.NoFlight;
        if (_filesAgain == id) return CommandResult.FilingBusy;
        if (!MayFileAnew(flight)) return CommandResult.QuestionChanged;
        DropFiling();
        _filesAgain = id;
        Apply(PlanEffects.None, now);
        return CommandResult.Ok;
    }

    /// <summary>"Go on without it": the filing is passed over, and the one that was seen counts again, so wayPoint connects by the same rules as before.</summary>
    public CommandResult GoOnUnfiled(string id, DateTimeOffset now)
    {
        if (_flight is not { } flight || flight.Id != id || !PlanGone(flight)) return CommandResult.QuestionChanged;
        return Answer(id, AskId.SubmitFiling, plan =>
        {
            plan.FileAgain();
            EndPlanStanding(flight, null);
            return plan.Skip(AskId.SubmitFiling, now);
        }, now);
    }
}
