using WayPoint.App;
using WayPoint.Core.Network;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The invented histories the fake source serves.</summary>
public sealed class HistoryFixtureTests
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "fixtures", "vatsim");
    private static readonly MemberId Id = new("9000001");

    private static INetworkHistorySource Source(string name, TimeProvider? delays = null)
    {
        var fixture = new FixtureNetwork(Folder, new ManualClock(), history: name, delays: delays);
        return fixture.PastOf(Plugins.VatsimPlugged.Over(Core.Plugins.PluginOutside.Nothing.With("vatsim", fixture)));
    }

    private static async Task<HistoryRead> Read(string name)
    {
        var delays = new ManualClock();
        var reading = new HistoryReader(Source(name, delays), TimeProvider.System, new() { Pause = TimeSpan.Zero })
            .ReadAsync(Id, new HashSet<string>(), (_, _) => { }, CancellationToken.None);
        for (var i = 0; i < 3000 && !reading.IsCompleted; i++)
        {
            delays.Advance(TimeSpan.FromSeconds(3));
            await Task.Delay(1);
        }
        return await reading;
    }

    [Theory]
    [InlineData("normal", 4, 1, 1, 3, true, null)]
    [InlineData("empty", 0, 0, 0, 0, true, null)]
    [InlineData("refused", 100, 0, 0, 2, true, HistoryStop.Refused)]
    [InlineData("slow", 200, 0, 0, 2, true, HistoryStop.NoAnswer)]
    [InlineData("wrong-shape", 0, 0, 0, 0, true, HistoryStop.Unreadable)]
    [InlineData("very-long", 5000, 0, 0, 1, true, HistoryStop.Pages)]
    public async Task Each_answer_is_served(string name, int sessions, int controllers, int unfinished, int routed, bool filings, HistoryStop? stop)
    {
        var read = await Read(name);
        Assert.Equal((sessions, controllers, unfinished, routed, filings, stop),
            (read.Sessions.Count, read.Controllers, read.Unfinished, read.Sessions.Count(s => s.From is not null), read.FilingsTold, read.Stop));
    }

    [Fact]
    public async Task The_refused_fixture_refuses_from_offset_100_and_a_repeat_has_new_ids_a_day_apart()
    {
        var source = Source("refused");
        var first = Assert.IsType<NetworkRead<HistoryPage>.Got>(await source.ReadHistoryAsync(Id, 0, 8, default)).Value;
        Assert.Equal((8, (int?)240), (first.Rows, first.Total));
        Assert.Equal(8, first.Entries.Select(e => e.Id).Distinct().Count());
        Assert.Equal(first.Entries[0].Start!.Value.AddDays(-1), first.Entries[4].Start);
        Assert.True((await source.ReadHistoryAsync(Id, 100, 8, default)).Refused);
    }

    [Fact]
    public void The_history_is_named_on_the_command_line_of_the_fake_source_only()
    {
        string[] fake = ["--sim", "fake", "--fixture", "f.jsonl"];
        Assert.Equal("normal", AppOptions.Parse(fake).NetworkHistory);
        foreach (var name in new[] { "normal", "empty", "refused", "slow", "wrong-shape", "very-long" })
            Assert.Equal(name, AppOptions.Parse([.. fake, "--vatsim-history", name.ToUpperInvariant()]).NetworkHistory);
        Assert.Contains("--vatsim-history is one of",
            Assert.Throws<OptionsException>(() => AppOptions.Parse([.. fake, "--vatsim-history", "other"])).Message);
        Assert.Contains("--sim fake", Assert.Throws<OptionsException>(() => AppOptions.Parse(["--vatsim-history", "empty"])).Message);
    }
}
