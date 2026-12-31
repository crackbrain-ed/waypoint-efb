using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Session;

namespace WayPoint.Tests;

/// <summary>When the PC is kept awake, over the recorded states of a flight.</summary>
public class KeepAwakeRuleTests
{
    private static Snapshot Read(string name) => JsonSerializer.Deserialize<Snapshot>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "snapshots", name + ".json")), Snapshot.Json)!;

    [Theory]
    [InlineData("start-empty", false)]
    [InlineData("started-sim-off", true)]
    [InlineData("prepare", true)]
    [InlineData("taxi-out", true)]
    [InlineData("cruise", true)]
    // Never dispatched, but under way.
    [InlineData("climb-by-itself", true)]
    [InlineData("taxi-in", true)]
    [InlineData("on-stand", true)]
    [InlineData("interrupted-sim-closed", false)]
    [InlineData("interrupted-restart", false)]
    [InlineData("resume-waiting", false)]
    public void It_holds_from_Dispatch_to_the_stand_and_not_while_interrupted(string name, bool holds)
    {
        var s = Read(name);
        Assert.Equal(holds, KeepAwakeRule.Wanted(s, true, s.Now));
        Assert.False(KeepAwakeRule.Wanted(s, false, s.Now));
    }

    [Fact]
    public void A_dispatched_flight_that_never_moves_lets_go_after_two_hours()
    {
        var s = Read("prepare");
        var at = s.Flight!.Start!.At;
        Assert.True(KeepAwakeRule.Wanted(s, true, at.AddMinutes(119)));
        Assert.False(KeepAwakeRule.Wanted(s, true, at.AddHours(2)));
        // One that moved holds for as long as it is.
        var moved = Read("cruise");
        Assert.True(KeepAwakeRule.Wanted(moved, true, moved.Flight!.Start!.At.AddHours(17)));
    }

    [Fact]
    public void A_parked_flight_lets_go_after_30_minutes_or_at_Done()
    {
        var s = Read("on-stand");
        var parked = s.Flight!.Figures.OnBlocksAt!.Value;
        Assert.True(KeepAwakeRule.Wanted(s, true, parked.AddMinutes(29)));
        Assert.False(KeepAwakeRule.Wanted(s, true, parked.AddMinutes(30)));
        Assert.False(KeepAwakeRule.Wanted(s with { Flight = s.Flight with { Closed = true } }, true, parked));
        Assert.True(KeepAwakeRule.Wanted(s with { Flight = s.Flight with { EndOpen = true } }, true, parked.AddMinutes(29)));

        // The time to the disconnect may be longer, and may run with the flight put away.
        Assert.True(KeepAwakeRule.Wanted(s with { DisconnectComes = true }, true, parked.AddMinutes(50)));
        Assert.True(KeepAwakeRule.Wanted(s with { DisconnectComes = true, Flight = null }, true, parked));
        Assert.False(KeepAwakeRule.Wanted(s with { DisconnectComes = true }, false, parked));

        // On blocks was not seen: the flight's end counts.
        var unseen = s with { Flight = s.Flight with { Figures = s.Flight.Figures with { OnBlocksAt = null }, EndedAt = parked.AddMinutes(5) } };
        Assert.True(KeepAwakeRule.Wanted(unseen, true, parked.AddMinutes(34)));
        Assert.False(KeepAwakeRule.Wanted(unseen, true, parked.AddMinutes(35)));
    }

    [Fact]
    public async Task The_service_tells_Windows_and_the_log_once_per_change()
    {
        var (awake, log, on) = (new FakeKeepAwake(), new List<string>(), true);
        await using var service = new KeepAwakeService(new SnapshotHub(), () => on, awake, log.Add);
        foreach (var name in new[] { "start-empty", "prepare", "cruise", "interrupted-sim-closed", "cruise" }) service.Look(Read(name));
        on = false;
        service.Look(Read("cruise"));
        Assert.Equal([true, false, true, false], awake.Calls);
        Assert.Equal(["Keeping the PC awake.", "No longer keeping the PC awake.", "Keeping the PC awake.", "No longer keeping the PC awake."], log);
    }
}
