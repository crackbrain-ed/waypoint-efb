using WayPoint.App;

namespace WayPoint.Tests;

public class FailedStartLogTests
{
    private static readonly string Pilots = new AppOptions().DataFolder;

    [Theory]
    [InlineData("--sim", "fake")]
    [InlineData("--nonsense", "1")]
    [InlineData("plain")]
    [InlineData("--data")]
    public void Wrong_arguments_never_write_into_the_pilots_log(params string[] args)
    {
        Assert.Throws<OptionsException>(() => AppOptions.Parse(args));
        Assert.Null(AppOptions.FailedLogFolder(args));
    }

    [Fact]
    public void Wrong_arguments_with_a_data_folder_are_told_there()
    {
        Assert.Equal(@"C:\Example\data", AppOptions.FailedLogFolder(["--sim", "fake", "--data", @"C:\Example\data"]));
        Assert.Equal(@"C:\Example\data", AppOptions.FailedLogFolder([@"--data=C:\Example\data", "--port", "x"]));
    }

    [Fact]
    public void A_plain_start_tells_the_pilots_own_log() => Assert.Equal(Pilots, AppOptions.FailedLogFolder([]));

    [Fact]
    public void A_start_by_Windows_at_sign_in_tells_it_too() => Assert.Equal(Pilots, AppOptions.FailedLogFolder(["--tray"]));
}
