using WayPoint.Core.Network;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Session;

/// <summary>The session's side of a filing made in wayPoint's own window, and of its one press.</summary>
public sealed partial class FlightSession
{
    /// <summary>How long a press waits for the feed to show the filing.</summary>
    private static readonly TimeSpan ProofWait = new FilingLimits().Confirm;
    /// <summary>How long the check waits for a feed before it says the network can't be read.</summary>
    internal static readonly TimeSpan FeedWait = TimeSpan.FromSeconds(60);

    /// <summary>Where the filing stands and whose it is. This and the next three are in memory only.</summary>
    private (string FlightId, FilingStep Step)? _filing;
    private (string FlightId, DateTimeOffset At)? _filingChecked;
    /// <summary>The flight whose job was given out: it is never started by itself again.</summary>
    private string? _filingStarted;
    /// <summary>The pilot opened a filing page themselves: no press of wayPoint's follows.</summary>
    private string? _filingByHand;
    private DateTimeOffset _clockNow;

    /// <summary>The held flight's filing record: its plan and its one press.</summary>
    public FilingRecord? FilingRecordOf => _flight?.State.Filing;

    private void DropFiling() => (_filing, _filingChecked, _filingStarted, _filingByHand, _filesAgain) = (null, null, null, null, null);

    /// <summary>The flight and its flow while their filing ask is open.</summary>
    private (StoredFlight Flight, PlanFlow Plan)? FilingAsk(string id, PlanFlow? held = null) =>
        _flight is { Status: FlightStatus.Open } flight && flight.Id == id && (held ?? Plan) is { } plan && plan.FlightId == id
        && On.Online && plan.StateOf(AskId.SubmitFiling) == "open" ? (flight, plan) : null;

    /// <summary>The switch is on, the pilot's id is there, and the flight's network has a form wayPoint can file on.</summary>
    private bool FilesForMe => Does(On.Network, Plugins.Contracts.SettingUse.File) && CanFileThere;

    private bool CanFileThere => Member is not null && OnNetwork.Filing is { InWindow: true };

    /// <summary>The network was switched off after the one press of this filing: what the page says to it is still read.</summary>
    private bool FilingSent => FilingPressedNow && (KeptOut(On.Network) || (On.Network is { } network && TakenOff(network))) && CanFileThere;

    /// <summary>Whether this flight's filing is still wayPoint's to make or to prove: the window may stay.</summary>
    public bool FilingHeld(string id) => !_rowsUnread && (FilesForMe || FilingSent) && (AwayOf(_flight) is null ? FilingAsk(id) is not null : AwayFiling(id) is not null);

    /// <summary>The one press of this filing is used: the flight's, or the one of a return to the network.</summary>
    private bool FilingPressedNow => (AwayOf(_flight) is { } away ? away.FiledAt : FilingOf(_flight)?.PressedAt) is not null;

    /// <summary>By the flight's own time too: the plan's is the planner's clock, which may be ahead of the PC's.</summary>
    private bool? FiledBeforeBackup(StoredFlight flight, PlanSummary plan) =>
        BeforeBackup(flight.Start is { At: var start } && start < plan.MadeAt ? start : plan.MadeAt);

    private bool KeepFilingPlan(StoredFlight flight, PlanFlow plan)
    {
        if (_rowsUnread || flight.State.Filing is { MayBeFiled: true } || plan.StateOf(AskId.SubmitFiling) is null || plan.Picked is not { } picked
            || FiledBeforeBackup(flight, picked) is not { } lost || (flight.State.Filing is not null && !(lost && flight.Status == FlightStatus.Open)))
            return false;
        FilingRecord? press;
        // Without the list nothing is kept, and a flight without a record is never filed by itself.
        try { press = plan.PressedBefore(picked) ?? PressedForEnded(picked, flight.Id); }
        catch (StoreException) { return false; }
        flight.State.Filing = press is not null ? press with { PlanId = picked.RequestId, Before = true }
            : lost ? new(picked.RequestId, null) { Before = true, ByHand = true, Of = FiledFlight.Of(picked) } : new(picked.RequestId, null);
        // What was said of a filing still to come is not so any more.
        if (lost && _filing?.FlightId == flight.Id) _filing = null;
        return true;
    }

    /// <summary>
    /// What was filed, or may have been, for a flight that has ended: this very plan, or, where the flight was cut short before the
    /// network showed the filing, one made again for the same flight.
    /// </summary>
    private FilingRecord? PressedForEnded(PlanSummary plan, string flight)
    {
        foreach (var ended in _recorder.Store.LoadNewest(_source, 10).Where(f => f.Id != flight))
            if (ended.State.Filing is { MayBeFiled: true } press && (press.PlanId == plan.RequestId
                || (ended.Status == FlightStatus.Incomplete && press.Of?.Same(plan) == true
                    && !_recorder.Store.LoadNetwork(ended.Id).Asks.Any(a => a.Id == AskIds.Shown(AskId.SubmitFiling) && a.ClosedHow == "seen"))))
                return press with { Of = press.Of ?? FiledFlight.Of(plan) };
        return null;
    }

    /// <summary>The pilot files: kept with the flight, so that neither a restart nor the next flight files it too.</summary>
    private void KeepByHand(StoredFlight flight, PlanFlow plan)
    {
        if (flight.State.Filing is { MayBeFiled: true } || plan.Picked is not { } picked) return;
        // Without a record yet: the flights that ended can't be read.
        flight.State.Filing = (flight.State.Filing ?? new(picked.RequestId, null)) with { ByHand = true, Of = FiledFlight.Of(picked) };
        _recorder.Touch();
        _recorder.Flush(_clockNow, stamp: false);
    }

    private bool AwaitsProof(StoredFlight flight) => FilingOf(flight)?.PressedAt is { } at && _clockNow - at < ProofWait;

    /// <summary>Why this flight can no longer be filed by wayPoint; null while it can.</summary>
    private FilingStep? Unfit(StoredFlight flight, PlanFlow plan) =>
        flight.State.MovedUnseen || flight.Stages.Any(s => s.Stage is not (null or Stages.FlightStage.Prepare)) ? new(FilingAt.Moved)
        : FilingOf(flight)?.PlanId != plan.Picked?.RequestId ? new(FilingAt.NoLongerFits)
        // A booked flight's plan that is not the booking's says what differs: the plan's value, then the booking's.
        : plan.BookingDifference is { } d ? new(FilingAt.ChecksDiffer, d.Field, d.Planned, d.Booked)
        : !plan.FilingChecksPass ? new(FilingAt.ChecksDiffer) : null;

    /// <summary>The automatic start, asked after each piece of work: a job only when everything allows it.</summary>
    public FilingJob? FilingDue(IFilingJobTold told, DateTimeOffset now)
    {
        _clockNow = now;
        if (ActsHeld) return null;
        if (AwayOf(_flight) is not null) return AwayFilingDue(told, now);
        if (_flight is not { } held || !FilesForMe || !FilingHeld(held.Id) || FilingAsk(held.Id) is not var (flight, plan)) return null;
        // wayPoint's own limit is over: the filing starts again by itself, with everything judged afresh.
        if (_filing is { Step: { At: FilingAt.Limited, Until: { } until } } limited && limited.FlightId == flight.Id && now >= until)
            (_filing, _filingStarted, _filingChecked) = (null, null, null);
        // A flight taken up from a backup, also while the network is not read.
        if (KeepFilingPlan(flight, plan))
        {
            _recorder.Touch();
            _recorder.Flush(now, stamp: false);
        }
        if (FilingOf(flight) is not { MayBeFiled: false } || _filingStarted == flight.Id || _filingByHand == flight.Id) return null;
        if (plan.Picked is not { } picked || Network is not { } network) return null;
        if (Unfit(flight, plan) is { } unfit) return Stop(unfit);
        if (_filingChecked?.FlightId != flight.Id) _filingChecked = (flight.Id, now);
        var since = BackupShown is { } shown && shown > _filingChecked.Value.At ? shown : _filingChecked.Value.At;
        if (!network.ReadSince(since, now)) return Stop(new(now - since >= FeedWait ? FilingAt.Unread : FilingAt.Checking));
        if (network.Another(picked) is { } another) return Stop(new(another));
        // The filing that is this plan's closes the ask by itself.
        if (network.FiledFor(picked) is not null) return null;
        // The flight before is still on the network: filing waits until a fresh feed shows the pilot offline.
        if (network.NetworkCallsign is { } on && (network.OnAnotherPlan(picked) || (picked.Callsign is { } planned && !on.Equals(planned, StringComparison.OrdinalIgnoreCase))))
            return Stop(new(FilingAt.StillConnected, on));
        if (network.StandingFor(picked) is not null) return Stop(new(FilingAt.OtherFiling));
        if (OnNetwork.Filing is not { } there || there.AddressOf(picked) is not { } address || there.TextIn(address) is not { } text)
            return Stop(new(FilingAt.NoText));
        if (FilingText.AgainstPlan(text, picked) is { } difference)
            return Stop(new(FilingAt.TextDiffers, difference.CantCompare ? "?" + difference.Field : difference.Field,
                difference.Planned, difference.Filed));
        _filingStarted = flight.Id;
        _filing = (flight.Id, new(FilingAt.Working));
        return new(flight.Id, picked.RequestId, address, text, false, told, FiledValues.From(text, picked)) { On = there };

        FilingJob? Stop(FilingStep step)
        {
            Say(flight.Id, step);
            return null;
        }
    }

    /// <summary>A stop or a wait said by the session alone. The log gets its name.</summary>
    private void Say(string id, FilingStep step)
    {
        if (_filing is { } held && held.FlightId == id && held.Step == step) return;
        _filing = (id, step);
        _log?.Invoke($"{OnNetwork.Names.Network} filing: {step.At}");
    }

    /// <summary>
    /// The one press of a flight: true only once it is in the file, with everything judged again. A save that fails leaves
    /// the flight marked as pressed, which is wrong towards not pressing.
    /// </summary>
    public bool MayFile(string id, string planId, DateTimeOffset now)
    {
        if (ActsHeld || !FilesForMe || !FilingHeld(id)) return false;
        if (AwayFiling(id) is { } away) return MayFileAgain(away, planId, now);
        if (FilingAsk(id) is not var (flight, plan)) return false;
        if (FilingOf(flight) is not { MayBeFiled: false } record) return false;
        if (WhyNoPress(flight, plan, planId, now) is { } why) return Held(why);
        if (_recorder.Store is ReopeningStore { IsOpen: false } || (_recorder.Failed && !_recorder.Flush(now))) return Held(FilingAt.NotRecorded);
        flight.State.Filing = record with { PressedAt = now, Of = plan.Picked is { } picked ? FiledFlight.Of(picked) : null };
        if (_filesAgain == id) (flight.State.PlanStanding, _filesAgain) = (flight.State.PlanStanding! with { Again = true }, null);
        _clockNow = now;
        _recorder.Touch();
        if (!_recorder.Flush(now)) return Held(FilingAt.NotRecorded);
        return true;

        bool Held(FilingAt why)
        {
            Say(id, new(why));
            return false;
        }
    }

    /// <summary>What a press is judged by: the plan, that it fits, and what the network shows now. Null when it may be made.</summary>
    private FilingAt? WhyNoPress(StoredFlight flight, PlanFlow plan, string planId, DateTimeOffset now)
    {
        var unfit = Unfit(flight, plan);
        if (unfit is { At: FilingAt.Moved }) return FilingAt.Moved;
        if (FilingOf(flight)?.PlanId != planId || _filingByHand == flight.Id || unfit is not null
            || plan.Picked is not { } picked || Network is not { } network) return FilingAt.NoLongerFits;
        if (FiledBeforeBackup(flight, picked) is not false) return FilingAt.CantTell;
        if (!network.Fresh(now) || network.FeedAt < BackupShown) return FilingAt.Unread;
        if (network.Another(picked) is { } another) return another;
        return network.FiledFor(picked) is not null || network.StandingFor(picked) is not null || network.OnAnotherPlan(picked) ? FilingAt.NoLongerFits : null;
    }

    /// <summary>The press that was allowed and is not made yet is still to be made: everything its yes was judged by, judged again.</summary>
    /// <param name="network">The id of the network it goes to.</param>
    public bool StillFiles(string id, string planId, string network, DateTimeOffset now)
    {
        if (ActsHeld || !FilesForMe || !FilingHeld(id) || OnNetwork.Filing?.Plugin != network) return false;
        if (AwayFiling(id) is { } away) return away.FiledAt is not null && WhyNoPressAgain(away, planId, now) is null;
        return FilingAsk(id) is var (flight, plan) && FilingOf(flight)?.PressedAt is not null && WhyNoPress(flight, plan, planId, now) is null;
    }

    /// <summary>A step of the window's job.</summary>
    public void FilingStepped(string id, FilingStep step)
    {
        if (!FilingHeld(id)) return;
        // With the press used the filing may exist.
        if (step.At is FilingAt.Closed or FilingAt.NoRuntime or FilingAt.Limited && FilingPressedNow) step = new(FilingAt.CantTell);
        _filing = (id, step);
    }

    /// <summary>
    /// wayPoint closed the job's window itself (the switch, another ID, rows unread): a step that says it works or waits
    /// would stay for ever. It reads as a closed window, and after a press as one that can't tell.
    /// </summary>
    public void FilingStopped(string id)
    {
        if (_filing is not { } held || held.FlightId != id || !(held.Step.Works || held.Step.Waits)) return;
        var pressed = _flight?.Id == id && FilingPressedNow;
        _filing = (id, new(pressed ? FilingAt.CantTell : FilingAt.Closed));
    }

    /// <summary>The pilot files themselves while a press was allowed. It is in the file as used, so it can't be told whether it was made.</summary>
    public void FilingTakenBack(string id)
    {
        if (_flight?.Id == id && FilingPressedNow) Say(id, new(FilingAt.CantTell));
    }

    private FilingStep? FilingStepOf(string id, PlanFlow plan)
    {
        if (_rowsUnread || !(FilesForMe || FilingSent)) return null;
        if (AwayOf(_flight) is not null)
            return AwayFiling(id) is not { } away ? null : _filing is { } again && again.FlightId == id ? again.Step : away.FiledAt is null ? null : new(FilingAt.CantTell);
        if (FilingAsk(id, plan) is not var (flight, _)) return null;
        if (_filing is { } held && held.FlightId == id) return held.Step;
        if (FilingOf(flight) is { Before: true, PressedAt: null, ByHand: true }) return new(FilingAt.CantTell);
        if (FilingOf(flight) is not { PressedAt: { } at } press) return null;
        // No window waits for the proof of a press made before the stop: the feed shows it by then, or the pilot is asked.
        return press.Before && AwaitsProof(flight) ? new(FilingAt.Pressed, Until: at + ProofWait) : new(FilingAt.CantTell);
    }

    /// <summary>The stops where the values are of use: one differs, or the form has to be filled in or corrected.</summary>
    private static bool NeedsValues(FilingAt at) => at is FilingAt.ChecksDiffer or FilingAt.TextDiffers or FilingAt.Differs
        or FilingAt.Missing or FilingAt.NoText or FilingAt.PageError or FilingAt.PageChanged;

    /// <summary>
    /// The values to file by hand: the link's, or the plan's when the link can't be read. Only where they are of use, or once
    /// the pilot has opened a page to file it themselves.
    /// </summary>
    private IReadOnlyList<CopyValue>? FilingCopy(string id, PlanFlow plan)
    {
        if (FilingStepOf(id, plan) is not { Works: false, Waits: false, At: not FilingAt.CantTell } step
            || !(NeedsValues(step.At) || _filingByHand == id) || plan.Picked is not { } picked)
            return null;
        var text = OnNetwork.Filing?.TextOf(picked);
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        (string Name, string? Value)[] values =
        [
            ("callsign", text?.Callsign ?? picked.Callsign), ("type", text?.Type ?? picked.AircraftIcao),
            ("departure", text?.Departure ?? picked.Origin.Icao), ("destination", text?.Destination ?? picked.Destination.Icao),
            ("alternate", text is null ? picked.Alternate : text.Alternate),
            ("level", text?.Level ?? (picked.InitialAltitudeFt is { } feet ? "F" + Math.Round(feet / 100).ToString("000", culture) : null)),
            ("off block", text?.OffBlock ?? picked.Times.EstOut?.UtcDateTime.ToString("HHmm", culture)),
            ("route", text?.Route ?? picked.Route),
        ];
        return values.Where(v => !string.IsNullOrEmpty(v.Value)).Select(v => new CopyValue(v.Name, v.Value!)).ToList();
    }

    /// <summary>
    /// The ask's button. With wayPoint filing it shows its window; else, or with <paramref name="site"/>, the answer is the
    /// address today's browser opens, and no press of wayPoint's follows.
    /// </summary>
    public (CommandResult Result, Uri? Address, FilingJob? Job) OpenFilingWindow(string id, bool site, IFilingJobTold told)
    {
        if (AwayOf(_flight) is not null) return OpenAwayFiling(id, site, told) ?? (CommandResult.AwayOver, null, null);
        var noWindow = _filing is { } f && f.FlightId == id && f.Step.At == FilingAt.NoRuntime;
        if (site || noWindow || !FilingHeld(id) || FilingAsk(id) is not var (flight, plan))
        {
            var (result, today) = OpenFiling(id);
            if (result == CommandResult.Ok)
            {
                _filingByHand = id;
                if (_flight is { } its && Plan is { } asks && asks.StateOf(AskId.SubmitFiling) == "open") KeepByHand(its, asks);
                // The filing is the pilot's now: no line promises that wayPoint files when its limit ends.
                if (_filing is { } held && held.FlightId == id && held.Step.Until is not null) _filing = (id, held.Step with { Until = null });
            }
            return (result, today, null);
        }
        if (plan.Picked is not { } picked || OnNetwork.Filing is not { } on || on.AddressOf(picked) is not { } address)
            return (CommandResult.NoFilingLink, null, null);
        // Pressed: the held window as it stands, else the form without the values, so nothing invites a second filing.
        if (FilingOf(flight) is { PressedAt: not null } or { Before: true, ByHand: true })
            return (CommandResult.Ok, null, new(id, picked.RequestId, new UriBuilder(address) { Query = "" }.Uri, null, true, told) { On = on });
        var step = _filing is { } h && h.FlightId == id ? h.Step : null;
        if (_filingStarted == id && step is { } going && (going.Works || going.Waits) && on.TextIn(address) is { } text)
            return (CommandResult.Ok, null, new(id, picked.RequestId, address, text, false, told, FiledValues.From(text, picked)) { On = on });
        // A window that only looks, opened by the pilot: from here on the filing is theirs.
        if (_filingStarted != id || step is not ({ Works: true } or { Waits: true }))
        {
            _filingByHand = id;
            KeepByHand(flight, plan);
        }
        return (CommandResult.Ok, null, new(id, picked.RequestId, address, null, true, told) { On = on });
    }
}
