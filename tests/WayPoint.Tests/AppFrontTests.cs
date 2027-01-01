using WayPoint.App;
using WayPoint.Core.Setup;
using WayPoint.Core.Starting;

namespace WayPoint.Tests;

/// <summary>"Open Pegasus" raises a window or starts a program that is not running; it never starts a second copy.</summary>
public sealed class AppFrontTests
{
    [Theory]
    [InlineData(FrontPresence.Raised, FrontResult.Brought)]
    [InlineData(FrontPresence.Hidden, FrontResult.Hidden)]
    public async Task A_running_program_is_never_started_again(FrontPresence present, FrontResult result)
    {
        var starter = new NotingStarter();
        var front = new WindowsAppFront(_ => "Pegasus", starter, _ => present);
        Assert.Equal(result, await front.BringAsync(ProgramId.Pegasus, CancellationToken.None));
        Assert.Empty(starter.Asked);
    }

    [Fact]
    public async Task Only_a_program_that_is_not_running_is_started()
    {
        var starter = new NotingStarter();
        var front = new WindowsAppFront(_ => "Pegasus", starter, _ => FrontPresence.None);
        Assert.Equal(FrontResult.Started, await front.BringAsync(ProgramId.Pegasus, CancellationToken.None));
        Assert.Equal([ProgramId.Pegasus], starter.Asked);
        Assert.Empty(starter.Behind);
    }
}
