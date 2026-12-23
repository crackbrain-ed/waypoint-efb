using WayPoint.Core.Network;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>What a changed, removed or unread VATSIM ID does to the stored network rows (the table of the Step 4 follow-up).</summary>
public sealed partial class PlanSessionTests
{
    private static readonly MemberId OtherId = MemberId.Parse("9000002")!;

    private IReadOnlyList<(string Kind, DateTimeOffset At, string Detail)> Rows(string id) =>
        _store.LoadNetwork(id).External.Select(r => (r.Kind, r.At, r.Detail)).ToList();

    /// <summary>Connected, filed, taxiing on an online flight; interrupted by a sim close and the core stopped.</summary>
    private string ConnectedAndStopped()
    {
        var id = Online();
        Filings(Filed);
        Feed(Pilot());
        Taxi();
        _session.Handle(new SimClosed(At(_t)));
        _session.Shutdown(At(_t));
        return id;
    }
}

public sealed partial class PlanSessionTests
{
    [Fact]
    public void Connecting_after_engine_start_takes_one_result_for_the_frozen_callsign_check()
    {
        var id = Online();
        Filings(Filed);
        Go(1, _ => Ground());
        Feed(null);
        Taxi();
        Assert.Equal(("waiting", "once connected"), Check("callsign"));

        Feed(Pilot());
        Assert.Equal("matches", Check("callsign")!.Value.State);
        Assert.Contains(_store.LoadNetwork(id).Checks, c => c.Id == "callsign" && c.State == "matches");
        Assert.Equal("online", Flight(_t).Network!.State);

        Feed(new(Cid, "XOTHER9", "2000", "4021", Filed with { FiledAt = null, Callsign = "XOTHER9" }));
        Assert.Equal("matches", Check("callsign")!.Value.State);
        Assert.Contains(_store.LoadNetwork(id).Checks, c => c.Id == "callsign" && c.State == "matches");
    }
}

public sealed partial class PlanSessionTests
{
    [Fact]
    public void A_failed_read_back_is_tried_again_and_later_rows_are_stored()
    {
        OnTheProgramsFile();
        var id = ConnectedAndStopped();
        ReopenFile();
        // Everything the file holds is gone from the file's view until a read-back worked: write nothing meanwhile.
        _session = New(new FailsOnce(_store) { FailNetwork = true });
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t + 1)));
        Assert.DoesNotContain(_store.LoadNetwork(id).External, r => r.Kind == "vatsimDisconnected");
        _session.Tick(At(_t + 10));
        _t += 11;
        Taxi();
        Feed(Pilot());
        var rows = _store.LoadNetwork(id).External;
        Assert.Contains(rows, r => r.Kind == "vatsimFiling");
        Assert.Contains(rows, r => r.Kind == "vatsimConnected");
    }

    [Fact]
    public void A_failed_read_back_then_a_corrected_id_leaves_nothing_of_the_other_member()
    {
        OnTheProgramsFile();
        var id = Online();
        _setup = _setup with { Member = OtherId };
        Filings(Filed with { Callsign = "XOTHER9" });
        Feed(new(OtherId.Value, "XOTHER9", "2000", "4021", Filed with { Callsign = "XOTHER9", FiledAt = null }));
        Taxi();
        _session.Handle(new SimClosed(At(_t)));
        _session.Shutdown(At(_t));
        Assert.Contains(_store.LoadNetwork(id).External, r => r.Detail.Contains("XOTHER9"));

        Reopen();
        _session = New(new FailsOnce(_store) { FailNetwork = true });
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t + 1)));
        _setup = _setup with { Member = MemberId.Parse(Cid) };
        _session.BindNetwork(At(_t + 2));
        // The read-back has not worked yet: nothing is deleted from the file.
        Assert.Contains(_store.LoadNetwork(id).External, r => r.Detail.Contains("XOTHER9"));
        _session.Tick(At(_t + 10));
        Assert.DoesNotContain(_store.LoadNetwork(id).External, r => r.Detail.Contains("XOTHER9"));
    }

    [Fact]
    public void A_read_back_that_keeps_failing_deletes_nothing_logs_once_and_is_tried_on_the_first_tick_then_every_5_s()
    {
        OnTheProgramsFile();
        var id = ConnectedAndStopped();
        var before = Rows(id);
        Reopen();
        var store = new FailsOnce(_store) { FailNetworkAlways = true };
        List<string> log = [];
        _session = New(store, log.Add);
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t + 1)));
        var tried = store.NetworkLoads;
        Assert.True(tried > 0);

        // The first tick tries again at once.
        _session.Tick(At(_t + 2));
        Assert.Equal(tried + 1, store.NetworkLoads);
        // Ticks inside the 5 s wait do not.
        _session.Tick(At(_t + 3));
        _session.Tick(At(_t + 6));
        Assert.Equal(tried + 1, store.NetworkLoads);
        for (var tick = 7; tick <= 40; tick += 5) _session.Tick(At(_t + tick));
        Assert.True(store.NetworkLoads > tried + 1);

        store.FailNetworkAlways = false;
        Assert.Equal(before, Rows(id));
        Assert.Single(log, line => line.StartsWith("The plan can't be read back"));
    }

    [Fact]
    public void A_failed_read_back_then_an_unchanged_id_keeps_every_row()
    {
        OnTheProgramsFile();
        var id = ConnectedAndStopped();
        var before = Rows(id);
        Reopen();
        _session = New(new FailsOnce(_store) { FailNetwork = true });
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t + 1)));
        _session.BindNetwork(At(_t + 2));
        _session.Tick(At(_t + 10));
        Assert.Equal(before, Rows(id));
    }
}

public sealed partial class PlanSessionTests
{
    [Fact]
    public void Connecting_late_under_another_callsign_says_both_values_and_the_same_after_a_restart()
    {
        OnTheProgramsFile();
        var id = Online();
        Filings(Filed);
        Go(1, _ => Ground());
        Feed(null);
        Taxi();
        Feed(new(Cid, "XOTHER9", "2000", "4021", Filed with { FiledAt = null, Callsign = "XOTHER9" }));
        var note = _store.LoadNetwork(id).Checks.Single(c => c.Id == "callsign");
        Assert.Equal("differs", note.State);
        Assert.Contains("XOTHER9", note.Note);
        Assert.Contains(Filed.Callsign!, note.Note);

        _session.Handle(new SimClosed(At(_t)));
        _session.Shutdown(At(_t));
        Reopen();
        Assert.Equal(CommandResult.Ok, _session.Resume(id, At(_t + 1)));
        Assert.Equal(note, _store.LoadNetwork(id).Checks.Single(c => c.Id == "callsign"));
    }
}
