using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.Core.Session;

/// <summary>A network read that may be made now, and whose it is.</summary>
/// <param name="Network">The flight's network: the id is for it alone.</param>
public sealed record NetworkTicket(string FlightId, int Generation, string Network, MemberId Id, bool WantsFilings);

public sealed partial class FlightSession
{
    private NetworkFlow? _network;

    /// <summary>The network of the flight held; another flight never sees it.</summary>
    private NetworkFlow? Network => _network is { } n && n.FlightId == _flight?.Id ? n : null;

    /// <summary>The pilot's id on the network of the flight held.</summary>
    private MemberId? Member => Its(On.Network).Member;

    public INetworkConnector Connector { get; set; } = new AskConnector();

    private static bool Moved(StoredFlight flight) => flight.Active || flight.Status != FlightStatus.Open;

    /// <summary>
    /// Reading runs from Start until Done, while the flight is open, or completed and still shown. Never while it is
    /// interrupted, and not once the next flight has begun.
    /// </summary>
    public NetworkTicket? NetworkRequest() =>
        _flight is { } flight && (flight.Status == FlightStatus.Open || OnStand(flight)) && !HeldForReport
        && Network is { } network && Plan is { } plan && Member is { } id && On.Network is { } on && !KeptOut(on)
        && (!Finished || network.BoundTo(id))
            ? new(flight.Id, _generation, on, id,
                network.CheckPending || (plan.StateOf(AskId.SubmitFiling) == "open" && (!Moved(flight) || AwaitsProof(flight))))
            : null;

    public void ApplyNetwork(NetworkTicket ticket, NetworkAnswer answer, DateTimeOffset now)
    {
        if (NetworkRequest() is not { } current || current.FlightId != ticket.FlightId || current.Generation != ticket.Generation
            || current.Network != ticket.Network || current.Id != ticket.Id)
        {
            _log?.Invoke($"An answer from {OnNetwork.Names.Network} for an earlier state of the flight was dropped.");
            return;
        }
        var (network, plan) = (Network!, Plan!);
        BindNetwork(ticket.Id, now);
        if (FlownOnNetwork is { } flown) TakeUp(flown);
        network.Apply(answer, ticket.Id, plan.Picked, now);
        if (answer.Feed is NetworkRead<NetworkFeed>.Got) FollowPlanStanding(network, now);
        plan = Plan!;
        if (answer.Atis is NetworkRead<AtisList>.Got atis) _atisStations = atis.Value.Stations;
        // A feed that did not answer says nothing about who is connected.
        bool? connected = answer.Feed is NetworkRead<NetworkFeed>.Got && network.Fresh(now) ? network.OnlineNow(now) : null;
        if (_anyLogonOf is { } of && of != (ticket.Network, ticket.Id)) _anyLogon = new();
        _anyLogonOf = (ticket.Network, ticket.Id);
        if (connected == true)
        {
            _anyLogon.Read(network.OwnSince, network.FeedAt!.Value);
            // At the gate it would close the ask to connect for a connection that is over.
            if (_flight is { } held && BeforeOffBlocks(held) && OfBefore(network)) connected = null;
        }
        Apply(plan.Network(network.Filed, connected, network.NetworkCallsign, now), now);
        if (connected == true) TakeFrozenCallsign(network, plan, now);
        if (connected == true) SeeCode(network, now);
        if (connected is { } online) FeedSeen(online, network.FeedAt!.Value, now);
        _atcLookedAt = null;
        LookAtAtc(now);
        JudgeDisconnect(now);
    }

    /// <summary>
    /// A callsign check frozen as "Waiting, once connected" takes the first result of a connection made after off
    /// blocks, once. The state is then no longer waiting. No other frozen check changes.
    /// </summary>
    private void TakeFrozenCallsign(NetworkFlow network, PlanFlow plan, DateTimeOffset now)
    {
        if (_rowsUnread || _flight is not { Status: FlightStatus.Open } flight || plan.Picked is not { } picked) return;
        if (!flight.Checks.Any(c => c.Id == "callsign" && c.State == "waiting")
            || network.CallsignCheck(picked, false) is not { } result) return;
        var row = new CheckRow(result.Id, result.State, result.Note, network.ComparedFor("callsign", picked, plan.Record?.PickedAt ?? now), null, now);
        flight.Checks = flight.Checks.Select(c => c.Id == "callsign" ? row : c).ToList();
        _recorder.Touch();
        _recorder.Flush(now);
    }

    /// <summary>
    /// The saved ID may have changed, or been removed: <see cref="NetworkFlow.Bind"/> decides what that does to
    /// what the flight held (interrupted ones too), so the stored rows always belong to the saved ID.
    /// </summary>
    public void BindNetwork(DateTimeOffset now) => BindNetwork(Member, now);

    private void BindNetwork(MemberId? id, DateTimeOffset now)
    {
        if (_flight is not { } flight || Network is not { } network || Plan is not { } plan) return;
        // Another member's filing and connection are not this pilot's: asks they closed are asked again.
        if (!network.Bind(id, Finished)) return;
        EndPlanStanding(flight, null);
        Apply(plan.ForgetNetwork(!Moved(flight), now), now);
    }

    private void JudgeDisconnect(DateTimeOffset now)
    {
        if (_flight is not { } flight || !OnStand(flight) || HeldForReport || ParkedCounts
            || Network is not { } network || Plan is not { } plan) return;
        Apply(plan.Parked(network.ParkedSince, network.OnlineNow(now), now), now);
    }

    /// <summary>The pilot files this flight on its booking at the airline, else on the network's own page.</summary>
    private bool FiledOnBooking => On.Booked && Site.SendsPlans;

    /// <summary>The filing page of the plan, while the ask for it is open.</summary>
    public (CommandResult Result, Uri? Address) OpenFiling(string id)
    {
        if (_flight?.Id != id) return (CommandResult.NoFlight, null);
        if (Plan?.StateOf(AskId.SubmitFiling) is not { } state) return (CommandResult.NoAsk, null);
        if ((state != "open" && !PlanGone(_flight)) || _flight.Status != FlightStatus.Open) return (CommandResult.AskClosed, null);
        if (FiledOnBooking)
            return AirlineAt is { } site ? (CommandResult.Ok, site.Uri) : (CommandResult.SetupNeeded, null);
        return OnNetwork.Filing?.AddressOf(Plan.Picked) is { } address
            ? (CommandResult.Ok, address) : (CommandResult.NoFilingLink, null);
    }

    /// <summary>The pilot's own flight on the network's map, checked again at the press by the rule that shows the button.</summary>
    public (CommandResult Result, Uri? Address) Track(string id, DateTimeOffset now)
    {
        if (_flight is not { } flight || flight.Id != id) return (CommandResult.NoFlight, null);
        return !KeptOut(On.Network) && Plan is { } plan && NetworkViewOf(flight, plan, now) is { CanTrack: true } && Member is { } member && OnNetwork.MapLink(member) is { } link
            ? (CommandResult.Ok, link) : (CommandResult.NotOnline, null);
    }

    /// <summary>"Check again": the read runs when the pace allows.</summary>
    public CommandResult CheckFiling(string id)
    {
        if (_flight?.Id != id) return CommandResult.NoFlight;
        if (Network is not { } network || Moved(_flight)) return CommandResult.NotOnlineFlight;
        network.CheckAgain();
        return CommandResult.Ok;
    }

    /// <param name="now">For the page; null for the checks that are stored.</param>
    private IReadOnlyList<CheckView> LiveChecks(PlanFlow plan, StoredFlight flight, DateTimeOffset? now = null)
    {
        List<CheckView> checks = [.. plan.Checks(Moved(flight))];
        if (Network is not { } network) return checks;
        // "done" is the pilot's own word while the network is off. Switched on again, a filing that differs is told all the same.
        var filed = plan.StateOf(AskId.SubmitFiling);
        if (network.FilingCheck(plan.Picked, filed == "skipped" || (filed == "done" && KeptOut(On.Network)), filed == "done") is { } filing) checks.Insert(1, filing);
        if (network.CallsignCheck(plan.Picked, plan.StateOf(AskId.Connect) is "skipped" or "done", now) is { } callsign) checks.Add(callsign);
        return checks;
    }

    private static List<CheckView> Stored(IReadOnlyList<CheckRow> rows) => rows.Select(r => new CheckView(r.Id, r.State, r.Note)).ToList();

    /// <summary>The checks are stored once, as they are at off blocks; later answers don't change them.</summary>
    private void FreezeChecks(StoredFlight flight, DateTimeOffset at)
    {
        if (_rowsUnread || Network is not { } network || Plan is not { Picked: { } picked } plan || flight.Checks.Count > 0) return;
        var planReadAt = plan.Record?.PickedAt ?? at;
        flight.Checks = LiveChecks(plan, flight)
            .Select(c => new CheckRow(c.Id, c.State, c.Note, network.ComparedFor(c.Id, picked, planReadAt), null, at)).ToList();
        _recorder.Touch();
    }

    /// <summary>Keeps the flight's ask and network rows as the flows have them. True when something changed.</summary>
    private bool SyncRows(StoredFlight flight, PlanFlow plan)
    {
        if (_rowsUnread) return false;
        // The rows mirror the flow: an ask it no longer holds is gone from the file too.
        var views = plan.Asks();
        var asks = flight.Asks.Where(a => views.Any(v => v.Id == a.Id) || a.Id == AskIds.Retired).ToList();
        foreach (var view in views)
        {
            var closed = view.ClosedAt is null ? null : view.State;
            var i = asks.FindIndex(a => a.Id == view.Id);
            var row = new AskRow(view.Id, view.Kind, i < 0 ? view.RaisedAt : asks[i].RaisedAt, view.ClosedAt, closed, view.Fact);
            if (i < 0) asks.Add(row);
            else asks[i] = row;
        }
        var changed = false;
        if (!asks.SequenceEqual(flight.Asks)) (flight.Asks, changed) = (asks, true);
        if (Network is { } network && network.Records() is var records && !records.SequenceEqual(flight.External))
            (flight.External, changed) = (records, true);
        return changed;
    }

    private NetworkView? NetworkViewOf(StoredFlight flight, PlanFlow plan, DateTimeOffset now)
    {
        var view = Network?.View(
            plan.Picked, plan.Start, plan.StateOf(AskId.SubmitFiling), plan.Briefing(Moved(flight), now), flight.Id == _doneId,
            Connector.Offer(plan.Picked), now, PlanFlown);
        if (view is null) return null;
        // "Online" alone is not enough: the data stays when the ID is removed, or another is saved after the flight.
        if (!KeptOut(On.Network) && view.State == "online" && Member is { } id && Network!.ConnectionOf(id) && OnNetwork.HasMap) view = view with { CanTrack = true };
        view = view with { Filing = view.Filing with { CanOpen = OnNetwork.Filing?.AddressOf(plan.Picked) is not null, Copy = FilingCopy(flight.Id, plan) } };
        if (!On.Booked) return view;
        // Where the booking has the button the filing page is the airline's site, so it opens whenever one is saved.
        return view with { Filing = FiledOnBooking ? view.Filing with { CanOpen = AirlineAt is not null } : view.Filing with { OnBooking = false } };
    }
}
