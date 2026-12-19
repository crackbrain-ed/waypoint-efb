using WayPoint.App;

namespace WayPoint.Tests;

/// <summary>The real Windows call, for the moment the test takes.</summary>
public class WindowsKeepAwakeTests
{
    [Fact]
    public void Windows_holds_what_was_asked_until_it_is_let_go()
    {
        using var awake = new WindowsKeepAwake();
        Assert.Equal(WindowsKeepAwake.Continuous, awake.Probe());
        awake.Hold(true);
        // Asked twice: the hold lasts, it is not only the timer set back once.
        Assert.Equal(WindowsKeepAwake.Continuous | WindowsKeepAwake.SystemRequired, awake.Probe());
        Assert.Equal(WindowsKeepAwake.Continuous | WindowsKeepAwake.SystemRequired, awake.Probe());
        awake.Hold(false);
        Assert.Equal(WindowsKeepAwake.Continuous, awake.Probe());
    }
}
