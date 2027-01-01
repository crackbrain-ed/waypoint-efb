using System.Net;
using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using Run = WayPoint.Tests.FilingWindowHostTests.Run;

namespace WayPoint.Tests;

/// <summary>The flight's plan is no longer on the network, before the pilot connects: asked after two feeds, and filed again on a press alone.</summary>
public sealed class PlanGoneTests
{
    private static readonly PlanGonePress[] All = [PlanGonePress.FileAgain, PlanGonePress.FileMyself, PlanGonePress.GoOn];

    private static async Task<IReadOnlyList<PlanGonePress>?> Asked(Run run)
    {
        // Its state is out with the next command.
        await run.Host.Command((_, _) => true);
        return run.Host.Latest.Flight!.PlanGone?.Presses;
    }

    private static async Task<IReadOnlyList<PlanGonePress>?> AfterFeeds(Run run, int feeds)
    {
        for (var i = 0; i < feeds; i++) await run.Feed();
        return await Asked(run);
    }

    private static Filing Now(Run run)
    {
        run.Source.Hand.Advance(TimeSpan.FromSeconds(1));
        return ScriptedVatsim.Plan(run.Source.Hand.GetUtcNow());
    }

    /// <summary>Filed, and seen in the network's live list.</summary>
    private static async Task Filed(Run run, bool listed = true, bool byWayPoint = true)
    {
        await run.Planned();
        await run.Feed();
        if (byWayPoint) await run.Until(() => run.Clicks == 1);
        run.Vatsim.Filed = Now(run);
        run.Vatsim.Prefile = listed ? run.Vatsim.Filed : null;
        await run.Feed();
        await run.Ask(a => State(a) == "seen");
    }

    private static async Task Gone(Run run)
    {
        await Filed(run);
        run.Vatsim.Prefile = null;
        Assert.Equal(All, await AfterFeeds(run, 2));
    }

    private static string? State(System.Text.Json.JsonElement ask) => ask.GetProperty("state").GetString();
    private static Task<(HttpStatusCode, System.Text.Json.JsonElement)> Press(Run run, string what) => run.Host.Post($"/api/flights/{run.Id}/filing/{what}");

    [Fact]
    public async Task It_is_asked_after_the_second_feed_and_goes_by_itself_once_the_plan_is_back()
    {
        await using var run = await Run.Start();
        await Filed(run);
        run.Vatsim.Prefile = null;
        Assert.Null(await AfterFeeds(run, 1));
        run.Vatsim.Silent = true;
        Assert.Null(await AfterFeeds(run, 2));
        run.Vatsim.Silent = false;
        Assert.Null(await AfterFeeds(run, 1));
        Assert.Equal(All, await AfterFeeds(run, 1));
        run.Vatsim.Prefile = run.Vatsim.Filed;
        Assert.Null(await AfterFeeds(run, 1));
        await run.Quiet();
        Assert.Equal((1, "seen"), (run.Clicks, State(Run.Filing(await run.Host.State()))));
    }

    [Theory]
    [InlineData("an hour without an answer")]
    [InlineData("the list is empty for everybody")]
    [InlineData("the list never had it")]
    public async Task Risks_2_and_4_nothing_is_asked(string what)
    {
        await using var run = await Run.Start();
        await Filed(run, listed: what != "the list never had it");
        (run.Vatsim.Prefile, run.Vatsim.Silent, run.Vatsim.Whole) = (null, what == "an hour without an answer", what != "the list is empty for everybody");
        for (var i = 0; i < 6; i++) { await run.Feed(600); Assert.Null(await Asked(run)); }
        run.Vatsim.Silent = false;
        Assert.Null(await AfterFeeds(run, 1));
    }

    [Fact]
    public async Task Risk_1_a_double_press_files_once_after_a_look_and_nothing_follows_by_itself()
    {
        await using var run = await Run.Start();
        await Gone(run);
        await run.Quiet();
        Assert.Equal(1, run.Clicks);
        var said = await Task.WhenAll(Press(run, "again"), Press(run, "again"));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], said.Select(s => s.Item1).Order());
        await run.Feed();
        await run.Until(() => run.Clicks == 2);
        // The filing before is still in the pilot's own list, and proves nothing.
        Assert.Null(await AfterFeeds(run, 3));
        await run.Quiet();
        Assert.Equal((2, "current"), (run.Clicks, State(Run.Filing(await run.Host.State()))));
        run.Vatsim.Prefile = run.Vatsim.Filed = Now(run);
        await run.Feed();
        await run.Ask(a => State(a) == "seen");
        run.Vatsim.Prefile = null;
        Assert.Equal(All, await AfterFeeds(run, 2));
        await run.Quiet();
        Assert.Equal(2, run.Clicks);
    }

    [Fact]
    public async Task A_plan_that_is_there_again_at_the_look_is_not_filed()
    {
        await using var run = await Run.Start();
        await Gone(run);
        await run.Host.Ok($"/api/flights/{run.Id}/filing/again");
        run.Vatsim.Prefile = run.Vatsim.Filed;
        Assert.Null(await AfterFeeds(run, 2));
        await run.Ask(a => State(a) == "seen");
        await run.Quiet();
        Assert.Equal(1, run.Clicks);
    }

    [Theory]
    [InlineData("question")]
    [InlineData("pressed, not filed")]
    [InlineData("filed again")]
    public async Task Risk_1_a_restart_files_nothing(string at)
    {
        using var folder = new TempFolder();
        string id;
        await using (var run = await Run.Start(folder: folder))
        {
            await Gone(run);
            id = run.Id;
            if (at != "question") await run.Host.Ok($"/api/flights/{id}/filing/again");
            if (at == "filed again")
            {
                await run.Feed();
                await run.Until(() => run.Clicks == 2);
            }
        }
        await using var again = await Run.Start(folder: folder);
        again.Id = id;
        Assert.Equal(at == "filed again" ? null : All, await AfterFeeds(again, 3));
        await again.Quiet();
        Assert.Equal(0, again.Clicks);
        if (at == "filed again") Assert.Equal("wayPoint doesn't know if the plan was filed. Look on myVATSIM first.", Run.Filing(await again.Host.State()).GetProperty("line").GetString());
    }

    [Fact]
    public async Task Go_on_without_it_ends_the_question_for_the_flight()
    {
        await using var run = await Run.Start();
        await Gone(run);
        await run.Host.Ok($"/api/flights/{run.Id}/filing/without");
        Assert.Null(await AfterFeeds(run, 3));
        await run.Quiet();
        Assert.Equal((1, "skipped"), (run.Clicks, State(Run.Filing(await run.Host.State()))));
        Assert.Equal(HttpStatusCode.Conflict, (await Press(run, "again")).Item1);
    }

    /// <summary>At the origin with the client ready, so that wayPoint would connect by itself, and the plan gone.</summary>
    private static async Task<VPilotHostTests.Run> ReadyToConnect(TempFolder folder)
    {
        var run = await VPilotHostTests.Run.Start(folder: folder);
        await run.Filed();
        run.Vatsim.Prefile = run.Vatsim.Filed;
        await run.Feed();
        run.Vatsim.Prefile = null;
        await run.Feed();
        await run.Feed();
        await run.Host.Command((_, _) => true);
        Assert.NotNull(run.Host.Latest.Flight!.PlanGone);
        return run;
    }

    private static async Task<VPilotHostTests.Run> Restarted(VPilotHostTests.Run run, TempFolder folder)
    {
        var (id, filed) = (run.Id, run.Vatsim.Filed);
        await run.DisposeAsync();
        var again = await VPilotHostTests.Run.Start(folder: folder);
        (again.Id, again.Vatsim.Filed) = (id, filed);
        await again.Sim(40);
        await again.Feed();
        await again.Sim(80);
        return again;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task While_it_is_asked_wayPoint_does_not_connect_by_itself(bool restart)
    {
        using var folder = new TempFolder();
        var run = await ReadyToConnect(folder);
        if (restart) run = await Restarted(run, folder);
        await using var ends = run;
        await run.Turns(20);
        Assert.Empty(run.VPilot.Sent);
        Assert.NotNull(run.Host.Latest.Flight!.PlanGone);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task After_Go_on_without_it_wayPoint_connects_as_before_and_files_nothing(bool restart)
    {
        using var folder = new TempFolder();
        var run = await ReadyToConnect(folder);
        await run.Host.Ok($"/api/flights/{run.Id}/filing/without");
        if (restart) run = await Restarted(run, folder);
        await using var ends = run;
        await run.Turns(1);
        await run.Counting("connect");
        Assert.Empty(run.VPilot.Sent);
        await run.Turns(20);
        Assert.Equal([new ClientCommand(true, "XAMPLE1", "XTWN")], run.VPilot.Sent);
        Assert.Null(await run.Host.Command((s, _) => s.FilingRecordOf?.PressedAt));
    }

    [Fact]
    public async Task The_pilots_own_way_leaves_the_filing_to_them_and_is_all_there_is_with_filing_off()
    {
        await using var run = await Run.Start();
        await Gone(run);
        await run.Host.Ok($"/api/flights/{run.Id}/filing/open", new { site = true });
        Assert.Equal([PlanGonePress.FileMyself, PlanGonePress.GoOn], await AfterFeeds(run, 1));
        await using var off = await Run.Start(on: false);
        await Filed(off, byWayPoint: false);
        off.Vatsim.Prefile = null;
        Assert.Equal([PlanGonePress.FileMyself, PlanGonePress.GoOn], await AfterFeeds(off, 2));
        Assert.Equal(HttpStatusCode.Conflict, (await Press(off, "again")).Item1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Risk_3_connecting_is_no_loss_and_ends_the_question(bool asked)
    {
        await using var run = await Run.Start();
        await Filed(run);
        run.Vatsim.Prefile = null;
        Assert.Equal(asked, await AfterFeeds(run, asked ? 2 : 1) is not null);
        run.Vatsim.Connected = run.Vatsim.Filed;
        Assert.Null(await AfterFeeds(run, 3));
        // Off again, the plan is not asked about any more.
        run.Vatsim.Connected = null;
        Assert.Null(await AfterFeeds(run, 3));
    }

    [Fact]
    public async Task Risk_3_the_clients_word_counts_before_the_feed_shows_the_connection()
    {
        await using var run = await Run.Start();
        await Filed(run);
        NetworkRead<NetworkFeed> Empty(DateTimeOffset now) => new NetworkRead<NetworkFeed>.Got(new(now, [], [], []) { PlansWhole = true }, now);
        bool Look(FlightSession s, DateTimeOffset now, ClientState link)
        {
            s.ClientTurn(now, TimeSpan.Zero, true, link);
            s.ApplyNetwork(s.NetworkRequest()!, new(Empty(now)), now);
            return s.Snapshot(now).Flight!.PlanGone is not null;
        }
        List<bool> asked = [];
        foreach (var link in new ClientState[] { new ClientState.Disconnected(), new ClientState.Connected("XAMPLE1", "XTWN"), new ClientState.Connected("XAMPLE1", "XTWN"), new ClientState.Disconnected(), new ClientState.Disconnected() })
        {
            run.Source.Hand.Advance(TimeSpan.FromSeconds(20));
            asked.Add(await run.Host.Command((s, now) => Look(s, now, link)));
        }
        Assert.Equal([false, false, false, false, true], asked);
    }

    [Fact]
    public async Task Off_blocks_ends_it()
    {
        await using var run = await Run.Start();
        await Gone(run);
        await run.OffBlocks();
        Assert.Null(await AfterFeeds(run, 3));
    }

    [Theory]
    [InlineData("XEXB", "XEXA", null)]
    [InlineData("XEXA", "XEXB", "2355")]
    public async Task Risk_5_a_plan_of_another_flight_or_day_does_not_close_it(string from, string to, string? offBlock)
    {
        await using var run = await Run.Start();
        await Gone(run);
        run.Vatsim.Prefile = Now(run) with { Departure = from, Arrival = to, OffBlock = offBlock };
        Assert.Equal(All, await AfterFeeds(run, 2));
        await run.Host.Ok($"/api/flights/{run.Id}/filing/again");
        await run.Feed();
        await run.Quiet();
        Assert.Equal(1, run.Clicks);
    }
}
