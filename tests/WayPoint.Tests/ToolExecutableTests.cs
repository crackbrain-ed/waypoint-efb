using WayPoint.Core.Setup;

namespace WayPoint.Tests;

public sealed class ToolExecutableTests
{
    private static string? Pick(string name, Func<string, bool>? exists, params string?[] candidates) =>
        ToolExecutable.Pick(name, candidates, exists ?? (_ => true));

    [Theory]
    [InlineData(@"C:\Apps\Tool\AS_FS.exe,0", @"C:\Apps\Tool\AS_FS.exe")]
    [InlineData(@"""C:\Apps\Tool\AS_FS.exe"",0", @"C:\Apps\Tool\AS_FS.exe")]
    [InlineData(@"""C:\Apps\Tool\AS_FS.exe""", @"C:\Apps\Tool\AS_FS.exe")]
    [InlineData(@"C:\Apps\Tool\as_fs.EXE,-12", @"C:\Apps\Tool\as_fs.EXE")]
    public void Icon_suffix_and_quotes_are_stripped(string recorded, string path) => Assert.Equal(path, Pick("AS_FS", null, recorded));

    [Theory]
    [InlineData(@"C:\Apps\Tool\Updater.exe")]
    [InlineData(@"C:\Apps\Tool\AS_FS.ico")]
    [InlineData(@"C:\Apps\Tool\AS_FS.exe.old")]
    [InlineData(@"Tool\AS_FS.exe")]
    [InlineData(@"\Tool\AS_FS.exe")]
    [InlineData(@"C:Tool\AS_FS.exe")]
    [InlineData(@"\\server\share\AS_FS.exe")]
    [InlineData(@"\\?\C:\Tool\AS_FS.exe")]
    [InlineData("")]
    [InlineData(null)]
    public void Anything_but_a_local_full_path_to_the_named_file_is_refused(string? recorded) => Assert.Null(Pick("AS_FS", null, recorded));

    [Fact]
    public void A_missing_file_gives_nothing() => Assert.Null(Pick("AS_FS", _ => false, @"C:\Apps\AS_FS.exe"));

    [Fact]
    public void The_first_match_wins_and_the_launcher_in_the_Pegasus_root_is_not_taken()
    {
        const string current = @"C:\Apps\Pegasus\current\Pegasus.exe";
        const string launcher = @"C:\Apps\Pegasus\Pegasus.exe";
        Assert.Equal(current, Pick("Pegasus", null, current + ",0", launcher));
        // What the detector offers: the icon and the install folder's "current", never the root.
        Assert.Equal(current, Pick("Pegasus", p => p == current || p == launcher, null, current));
    }

    [Fact]
    public void The_install_folder_is_used_when_the_icon_is_no_program() =>
        Assert.Equal(@"C:\Apps\AS\AS_FS.exe", Pick("AS_FS", null, @"C:\Apps\AS\icon.ico", @"C:\Apps\AS\AS_FS.exe"));

    [Fact]
    public void The_closable_tools_are_the_programs_beside_the_sim_and_each_has_a_process_name()
    {
        Assert.Equal([ProgramId.Any2Gsx, ProgramId.Gsx, ProgramId.ActiveSky, ProgramId.VPilot, ProgramId.Pegasus], Support.Programs.Closable);
        Assert.All(Support.Programs.All, t => Assert.NotNull(Support.Programs.ProcessName(t)));
        Assert.Null(Support.Programs.ProcessName(ProgramId.SimBrief));
    }

    [Fact]
    public void The_fixed_detector_names_an_invented_program_for_each_closable_tool()
    {
        var detector = new FixedProgramDetector(Support.Programs);
        foreach (var tool in Support.Programs.Closable)
            Assert.EndsWith(Support.Programs.ProcessName(tool) + ".exe", detector.Executable(tool));
    }
}
