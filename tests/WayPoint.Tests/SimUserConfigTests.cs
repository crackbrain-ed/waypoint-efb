using WayPoint.App;
using WayPoint.Core.Sim;

namespace WayPoint.Tests;

public sealed class SimUserConfigTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private string Config => Path.Combine(_folder.Path, "UserCfg.opt");
    public void Dispose() => _folder.Dispose();

    [Fact]
    public void The_packages_folder_is_read_while_the_sim_holds_the_file()
    {
        File.WriteAllText(Config, $"Version 1\n{{Graphics\n}}\n  InstalledPackagesPath \"{_folder.Path}\"\nInstalledPackagesPath \"C:\\second\"\n");
        using var held = new FileStream(Config, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        Assert.Equal(_folder.Path, SimUserConfig.PackagesPath(Config));
    }

    [Theory]
    [InlineData("")]
    [InlineData("InstalledPackagesPath \"\"")]
    [InlineData("InstalledPackagesPath \"some\\folder\"")]
    [InlineData("InstalledPackagesPath \"C:\\example\\not there\"")]
    [InlineData("Other \"InstalledPackagesPath\"")]
    public void A_file_that_names_no_folder_gives_none(string line)
    {
        File.WriteAllText(Config, line);
        Assert.Null(SimUserConfig.PackagesPath(Config));
    }

    [Fact]
    public void A_missing_file_throws_and_a_cancelled_read_stops()
    {
        Assert.Throws<FileNotFoundException>(() => SimUserConfig.PackagesPath(Config));
        File.WriteAllText(Config, "Version 1\n");
        Assert.Throws<OperationCanceledException>(() => SimUserConfig.PackagesPath(Config, new(true)));
    }

    /// <summary>Only the names are put together: neither place is looked at.</summary>
    [Fact]
    public void Each_copy_of_the_sim_has_its_own_file()
    {
        Assert.EndsWith(@"\Packages\Microsoft.Limitless_8wekyb3d8bbwe\LocalCache\UserCfg.opt", WindowsSimStart.UserConfig(SimCopy.Store));
        Assert.EndsWith(@"\Microsoft Flight Simulator 2024\UserCfg.opt", WindowsSimStart.UserConfig(SimCopy.Steam));
        Assert.Null(WindowsSimStart.UserConfig(SimCopy.None));
    }
}
