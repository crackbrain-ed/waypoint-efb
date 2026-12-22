using WayPoint.Core.Network;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class FixtureVatsimSourceTests
{
    [Fact]
    public async Task A_press_early_in_the_replay_is_still_stamped_after_the_invented_plan()
    {
        var clock = new ManualClock();
        var source = new FixtureNetwork(Path.Combine(AppContext.BaseDirectory, "fixtures", "vatsim"), clock);
        var start = clock.GetUtcNow();
        source.Started(start);
        // The invented plan is dated 30 s into the replay; a quick press is earlier.
        var pressed = start.AddSeconds(20);
        source.Step = step => step == "filed" ? (true, pressed) : (false, null);
        clock.Advance(TimeSpan.FromSeconds(26));
        var read = Assert.IsType<NetworkRead<FilingList>.Got>(await Plugins.VatsimPlugged.Over(Core.Plugins.PluginOutside.Nothing.With("vatsim", source)).ReadFilingsAsync(MemberId.Parse("9000001")!, default));
        Assert.True(Assert.Single(read.Value.Filings).FiledAt > start.AddSeconds(30));
    }
}
