using WayPoint.App;
using WayPoint.Core.Sim;
using PluginState = WayPoint.App.CompanionState;

namespace WayPoint.Tests;

/// <summary>Temporary folders only: no real vPilot folder is looked at or written.</summary>
public sealed class VPilotPluginFolderTests : IDisposable
{
    private static readonly WayPoint.Core.Plugins.PluginEntry Client = Support.BuiltIns().Find(ProgramId.VPilot)!;
    private static readonly WayPoint.Core.Setup.KnownProgram Program = Support.Programs.Find(ProgramId.VPilot)!;
    private static readonly WayPoint.Core.Plugins.Contracts.OwnFile Declared = Client.Manifest!.File!;
    private readonly TempFolder _folder = new();
    private readonly string _source, _vPilot, _target;
    private bool? _running = false;
    private bool _found = true;

    public VPilotPluginFolderTests()
    {
        _vPilot = Path.Combine(_folder.Path, "vPilot");
        Directory.CreateDirectory(_vPilot);
        _source = Path.Combine(_folder.Path, "built.dll");
        File.WriteAllText(_source, "ours, new");
        _target = Path.Combine(_vPilot, "Plugins", Declared.File);
    }

    public void Dispose() => _folder.Dispose();

    // Stands for the version data: a file that begins "ours" is wayPoint's.
    private VPilotPluginFolder Plugin(string? source = "built") => new(SimSourceKind.Real, Program, Declared, source == "built" ? _source : source,
        () => _found ? _vPilot : null, () => _running, path => File.ReadAllText(path).StartsWith("ours") ? "wayPoint" : "another");

    private void There(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_target)!);
        File.WriteAllText(_target, content);
    }

    [Fact]
    public void It_is_copied_when_absent_replaced_when_older_and_left_when_equal()
    {
        var plugin = Plugin();
        Assert.Equal(PluginState.NextStart, plugin.Apply(true));
        Assert.Equal("ours, new", File.ReadAllText(_target));
        Assert.Equal([_target], Directory.GetFiles(Path.GetDirectoryName(_target)!));
        // Still not loaded until vPilot has started.
        Assert.Equal(PluginState.NextStart, plugin.Apply(true));
        _running = true;
        Assert.Equal(PluginState.Ready, plugin.Apply(true));
        _running = false;
        There("ours, old");
        Assert.Equal(PluginState.NextStart, plugin.Apply(true));
        Assert.Equal("ours, new", File.ReadAllText(_target));
        var written = File.GetLastWriteTimeUtc(_target);
        Assert.Equal(PluginState.Ready, Plugin().Apply(true));
        Assert.Equal(written, File.GetLastWriteTimeUtc(_target));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public void Nothing_is_written_or_removed_while_vPilot_runs_or_may_run(bool? running)
    {
        var plugin = Plugin();
        _running = running;
        Assert.Equal(PluginState.Waits, plugin.Apply(true));
        Assert.False(Directory.Exists(Path.GetDirectoryName(_target)));
        There("ours, old");
        Assert.Equal(PluginState.Waits, plugin.Apply(true));
        Assert.Equal(PluginState.Waits, plugin.Apply(false));
        Assert.Equal("ours, old", File.ReadAllText(_target));
        // Done at vPilot's stop.
        _running = false;
        Assert.Equal(PluginState.Ready, plugin.Apply(false));
        Assert.False(File.Exists(_target));
    }

    [Fact]
    public void Another_file_of_that_name_and_other_plugins_are_left_alone()
    {
        There("somebody's");
        var other = Path.Combine(_vPilot, "Plugins", "Other.dll");
        File.WriteAllText(other, "ours too, but not that name");
        Assert.Equal(PluginState.Foreign, Plugin().Apply(true));
        Assert.Equal(PluginState.Foreign, Plugin().Apply(false));
        Assert.Equal("somebody's", File.ReadAllText(_target));
        There("ours, old");
        Assert.Equal(PluginState.Ready, Plugin().Apply(false));
        Assert.True(File.Exists(other));
        // Off with nothing there writes nothing.
        Assert.Equal(PluginState.Ready, Plugin().Apply(false));
    }

    [Fact]
    public void A_build_without_the_plugin_a_missing_vPilot_and_a_held_file_are_said()
    {
        Assert.Equal(PluginState.LeftOut, Plugin(source: null).Apply(true));
        Assert.Equal(PluginState.LeftOut, Plugin(source: Path.Combine(_folder.Path, "no.dll")).Apply(true));
        // Off still takes its own file away.
        There("ours, old");
        Assert.Equal(PluginState.Ready, Plugin(source: null).Apply(false));
        Assert.False(File.Exists(_target));
        _found = false;
        Assert.Equal(PluginState.NotFound, Plugin().Apply(true));
        _found = true;
        There("ours, old");
        using (File.Open(_target, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Equal(PluginState.Failed, Plugin().Apply(true));
    }

    [Theory]
    [InlineData(@"\\nowhere.invalid\share\vPilot")]
    [InlineData(@"\\?\C:\vPilot")]
    [InlineData(@"vPilot")]
    [InlineData(@"C:vPilot")]
    [InlineData(null)]
    public void A_folder_on_the_network_or_not_written_out_is_not_used(string? folder)
    {
        // Null stands for the test's own folder reached by a way back up.
        var way = folder ?? Path.Combine(_vPilot, "..", "vPilot");
        var plugin = new VPilotPluginFolder(SimSourceKind.Real, Program, Declared, _source, () => way, () => false, _ => "wayPoint");
        Assert.Equal(PluginState.NotFound, plugin.Apply(true));
        There("ours, old");
        Assert.Equal(PluginState.Ready, plugin.Apply(false));
        Assert.True(File.Exists(_target));
    }

    [Theory]
    [InlineData(DriveType.Fixed)]
    [InlineData(DriveType.Removable)]
    [InlineData(DriveType.Network)]
    [InlineData(DriveType.CDRom)]
    [InlineData(DriveType.NoRootDirectory)]
    [InlineData(DriveType.Unknown)]
    public void Only_a_fixed_drive_is_written_to(DriveType kind)
    {
        var plugin = new VPilotPluginFolder(SimSourceKind.Real, Program, Declared, _source, () => _vPilot, () => false, _ => "wayPoint",
            driveType: root => root == _vPilot[..3] ? kind : DriveType.Unknown);
        Assert.Equal(kind == DriveType.Fixed ? PluginState.NextStart : PluginState.NotFound, plugin.Apply(true));
        Assert.Equal(kind == DriveType.Fixed, File.Exists(_target));
    }

    [Fact]
    public void A_replay_never_writes_beside_vPilot() => Assert.Throws<InvalidOperationException>(() =>
        new VPilotPluginFolder(SimSourceKind.Replay, Program, Declared, _source, () => _vPilot, () => false));
}
