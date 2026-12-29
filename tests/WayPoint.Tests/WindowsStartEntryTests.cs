using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using WayPoint.App;
using WayPoint.Core.Plans;
using WayPoint.Core.Reset;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>1.0.15 C2, "Start with Windows". Only a stand-in for Windows' list: nothing here reaches this PC's own.</summary>
public sealed class WindowsStartEntryTests : IDisposable
{

    private sealed class List : IWindowsStartList
    {
        public string? Held;
        public Exception? Refuses;
        public readonly List<string> Did = [];
        public string? Read() => Held;
        public void Write(string command) => Do("write", command);
        public void Remove() => Do("remove", null);
        private void Do(string what, string? command)
        {
            if (Refuses is { } e) throw e;
            Did.Add(what);
            Held = command;
        }
    }

    private readonly TempFolder _folder = new();
    private readonly List _list = new();
    private readonly List<string> _log = [];
    /// <summary>An installed wayPoint: its folder, and the updater beside it.</summary>
    private string Here => Installed("Example Pilot");
    private string Command => $"\"{Here}\" --tray";
    public void Dispose() => _folder.Dispose();

    private string Program(string at) => Path.Combine(Directory.CreateDirectory(Path.Combine(_folder.Path, at, "current")).FullName, "WayPoint.App.exe");
    private string Installed(string at)
    {
        var program = Program(at);
        File.WriteAllText(Path.Combine(_folder.Path, at, "Update.exe"), "");
        return program;
    }

    private WindowsStartEntry Entry(string? program = null) => WindowsStartEntry.For(new(), false, () => _list, program ?? Here, _log.Add);

    private string Settings => Path.Combine(_folder.Path, "settings.json");
    private SetupService Service(WindowsStartEntry? entry = null, ISettingsStore? store = null) =>
        new(store ?? new JsonSettingsStore(_folder.Path, _ => { }), new PlanReader(new NoSimBrief(), _ => { }), new FixedProgramDetector(Support.Programs)) { StartEntry = entry ?? Entry() };
    private static Task<SetupResult> Switch(SetupService setup, bool on) => setup.WindowAsync(null, null, setup.View().Version, startWithWindows: on);

    [Fact]
    public async Task It_is_off_at_first_and_the_switch_writes_and_removes_the_entry()
    {
        File.WriteAllText(Settings, """{"stored":true,"finishedLater":false,"scenarios":["justFly"],"tools":{"gsx":true}}""");
        var setup = Service();
        setup.FollowStartEntry();
        Assert.False(setup.View().Window.StartWithWindows);
        Assert.Empty(_list.Did);
        Assert.Equal(SetupResult.Ok, await Switch(setup, true));
        Assert.Equal(Command, _list.Held);
        // After a restart it is still on, and nothing is written again.
        var next = Service();
        next.FollowStartEntry();
        Assert.True(next.View().Window.StartWithWindows);
        // Another switch leaves it alone.
        Assert.Equal(SetupResult.Ok, await next.WindowAsync(true, null, next.View().Version));
        Assert.Equal((true, "write"), (next.View().Window.StartWithWindows, string.Join(' ', _list.Did)));
        Assert.Equal(SetupResult.Ok, await Switch(next, false));
        Assert.Equal((false, null, "write remove"), (next.View().Window.StartWithWindows, _list.Held, string.Join(' ', _list.Did)));
    }

    /// <summary>C2-R1: whatever the settings file says, the command is the running program and --tray.</summary>
    [Theory]
    [InlineData("true", true)]
    [InlineData("true,\"startCommand\":\"C:\\\\Evil\\\\evil.exe\",\"path\":\"evil.exe\",\"communityFolder\":\"evil.exe\",\"callMe\":\"evil.exe\"", true)]
    [InlineData("\"C:\\\\Evil\\\\evil.exe\"", false)]
    [InlineData("\"\\\" & evil.exe\"", false)]
    [InlineData("[\"evil.exe\"]", false)]
    [InlineData("1", false)]
    public void Nothing_in_the_settings_file_gets_into_the_command(string value, bool on)
    {
        File.WriteAllText(Settings, $$"""{"stored":true,"finishedLater":false,"scenarios":["justFly"],"tools":{},"startWithWindows":{{value}}}""");
        Service().FollowStartEntry();
        Assert.Equal(on ? Command : null, _list.Held);
    }

    /// <summary>C2-R1: the parts that make a command, and a program that is not wayPoint's own.</summary>
    [Fact]
    public void Only_wayPoints_own_program_gets_a_command()
    {
        Assert.Equal(Command, WindowsStartEntry.Command(Here));
        foreach (var other in new[] { null, "", "WayPoint.App.exe", @"C:\Example\dotnet.exe", "C:\\Example\\\" evil\\WayPoint.App.exe", $@"C:\{new string('a', 240)}\WayPoint.App.exe" })
        {
            Assert.Null(WindowsStartEntry.Command(other));
            Assert.False(WindowsStartEntry.For(new(), false, () => _list, other, _log.Add).Set(true));
        }
        Assert.Empty(_list.Did);
        // The command is one that wayPoint takes, and an argument with a value of its own is none.
        Assert.True(AppOptions.Parse(["--tray"]).Tray);
        Assert.False(AppOptions.Parse([]).Tray);
        Assert.Throws<OptionsException>(() => AppOptions.Parse(["--tray=evil.exe"]));
        Assert.Throws<OptionsException>(() => AppOptions.Parse(["--tray", "evil.exe"]));
    }

    public static TheoryData<string[], bool> NotThePilots => new()
    {
        { ["--data", @"C:\Example\data"], false },
        { ["--sim", "fake", "--fixture", "example.jsonl"], false },
        { ["--fixture", "example.jsonl"], false },
        { [], true },
        { ["--tray"], true },
    };

    /// <summary>C2-R2: such a run is never even given the list, not by the switch, not at its start and not by its reset.</summary>
    [Theory, MemberData(nameof(NotThePilots))]
    public async Task A_run_that_is_not_the_pilots_own_never_reaches_the_list(string[] args, bool test)
    {
        _list.Held = "the pilot's own";
        var entry = WindowsStartEntry.For(AppOptions.Parse(args), test, () => throw new InvalidOperationException("the list was asked for"), Here, _log.Add);
        var setup = Service(entry);
        Assert.Equal(SetupResult.Ok, await Switch(setup, true));
        setup.FollowStartEntry();
        Assert.Equal(SetupResult.Ok, await Switch(setup, false));
        setup.FollowStartEntry();
        var reset = new FolderReset(_folder.Path);
        reset.Ask(ResetKind.Everything);
        Assert.NotNull(reset.RunPending());
        Assert.True(entry.Set(false));
        Assert.Equal("the pilot's own", _list.Held);
        Assert.Empty(_log);
    }

    /// <summary>C2-R2: the pilot's own is the real sim with the usual folder, also when that folder is named.</summary>
    [Fact]
    public void The_pilots_own_run_is_known_by_its_folder()
    {
        var usual = new AppOptions().DataFolder;
        foreach (var args in new string[][] { [], ["--tray"], ["--port", "9400"], ["--data", usual], ["--data", usual.ToUpperInvariant() + @"\"] })
            Assert.True(WindowsStartEntry.IsPilots(AppOptions.Parse(args)), string.Join(' ', args));
        Assert.False(WindowsStartEntry.IsPilots(AppOptions.Parse(["--data", Path.Combine(usual, "other")])));
    }

    /// <summary>C2-R2: a build started from its own folder, on the pilot's data: it takes nothing over, removes nothing and does not pretend.</summary>
    [Fact]
    public async Task Only_an_installed_wayPoint_changes_the_entry()
    {
        var built = Program("Built");
        Assert.False(WindowsStartEntry.Installed(built));
        var setup = Service(Entry(built));
        Assert.Equal(SetupResult.NotInWindows, await Switch(setup, true));
        Assert.False(setup.View().Window.StartWithWindows);

        // The installed one has it on: the build changes nothing at its start, and with its off the entry stays for the installed one to remove.
        Assert.Equal(SetupResult.Ok, await Switch(Service(), true));
        setup = Service(Entry(built));
        setup.FollowStartEntry();
        Assert.Equal((true, Command), (setup.View().Window.StartWithWindows, _list.Held));
        Assert.Equal(SetupResult.Ok, await Switch(setup, false));
        Assert.Equal((Command, "write"), (_list.Held, string.Join(' ', _list.Did)));
        Service().FollowStartEntry();
        Assert.Null(_list.Held);
    }

    /// <summary>C2-R3: an uninstall and a change of version remove it, from the installed wayPoint only.</summary>
    [Fact]
    public void The_updaters_hooks_remove_it()
    {
        var program = Program("Hooked");
        _list.Held = Command;
        // A build that the updater does not look after, and a test's run of a hook.
        WindowsStartEntry.Leave(false, program, () => _list);
        WindowsStartEntry.Leave(false, null, () => _list);
        Installed("Hooked");
        WindowsStartEntry.Leave(true, program, () => _list);
        Assert.Empty(_list.Did);
        WindowsStartEntry.Leave(false, program, () => _list);
        Assert.Equal((null, "remove"), (_list.Held, string.Join(' ', _list.Did)));
    }

    /// <summary>C2-R3: where Program calls what is tested here.</summary>
    [Fact]
    public void Program_asks_at_the_hooks_at_a_reset_and_at_each_start()
    {
        var program = File.ReadAllText(Path.Combine(BuildOutputTests.Root(), "src", "WayPoint.App", "Program.cs"));
        const string Leave = "WindowsStartEntry.Leave(UnseenWindows.Test, Environment.ProcessPath, () => new WindowsStartList())";
        var places = new[] { $".OnBeforeUpdateFastCallback(_ => {Leave})", ".OnBeforeUninstallFastCallback(_ =>", $"{Leave};", ".Run();",
            "WindowsStartEntry.For(options, UnseenWindows.Test, () => new WindowsStartList(), Environment.ProcessPath, log.Write)",
            "if (reset.RunPending() is { } done)", "startEntry.Set(false);", "StartEntry = startEntry };", "setup.FollowStartEntry();", "if (options.Tray) moments.End();" }
            .Select(text => program.IndexOf(text, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, places);
        Assert.Equal(places.Order(), places);
        Assert.Equal(3, program.Split("new WindowsStartList()").Length - 1);
        Assert.Contains("ShowsWindow: !options.Tray,", program);
    }

    /// <summary>C2-R3: a settings reset takes the switch, and the entry goes also when the file could not be removed.</summary>
    [Fact]
    public async Task A_reset_removes_it_and_a_start_from_a_new_path_writes_it_anew()
    {
        Assert.Equal(SetupResult.Ok, await Switch(Service(), true));
        var moved = Installed("Moved");
        Service(Entry(moved)).FollowStartEntry();
        Assert.Equal($"\"{moved}\" --tray", _list.Held);

        new FolderReset(_folder.Path).Run(ResetKind.Settings);
        var entry = Entry();
        Assert.True(entry.Set(false));
        Assert.Null(_list.Held);
        var after = Service(entry);
        after.FollowStartEntry();
        Assert.False(after.View().Window.StartWithWindows);
        Assert.Equal("write write remove", string.Join(' ', _list.Did));

        // An older wayPoint has saved the settings without the switch: the page says off, so the entry goes.
        _list.Held = Command;
        after.FollowStartEntry();
        Assert.Null(_list.Held);
        // After a reset the window comes, whoever started the wayPoint before it.
        Assert.Equal(["--port", "9400"], AppRestart.Again(["--tray", "--port", "9400", "--reset"]));
    }

    [Fact]
    public void With_settings_that_cannot_be_read_the_entry_stays()
    {
        _list.Held = Command;
        Service(store: new NoSettings()).FollowStartEntry();
        Assert.Empty(_list.Did);
    }

    private sealed class NoSettings : ISettingsStore
    {
        public SetupSettings? Load() => null;
        public bool Save(SetupSettings settings) => false;
    }

    /// <summary>Reads as a first start and saves nothing.</summary>
    private sealed class FullDisk : ISettingsStore
    {
        public SetupSettings? Load() => SetupSettings.Empty;
        public bool Save(SetupSettings settings) => false;
    }

    /// <summary>C2.7: what Windows refuses is not saved, and what can't be saved does not stay in Windows.</summary>
    [Fact]
    public async Task The_switch_and_the_entry_never_part()
    {
        var setup = Service();
        _list.Refuses = new UnauthorizedAccessException(Here);
        Assert.Equal(SetupResult.NotInWindows, await Switch(setup, true));
        Assert.False(setup.View().Window.StartWithWindows);
        Assert.False(File.Exists(Settings));
        _list.Refuses = null;
        // An old page changes nothing in Windows either.
        Assert.Equal(SetupResult.SetupChanged, await setup.WindowAsync(null, null, "old", startWithWindows: true));
        Assert.Empty(_list.Did);
        Assert.Equal(SetupResult.Ok, await Switch(setup, true));
        _list.Refuses = new IOException(Here);
        Assert.Equal(SetupResult.NotInWindows, await Switch(setup, false));
        Assert.True(setup.View().Window.StartWithWindows);

        (_list.Refuses, _list.Held) = (null, null);
        _list.Did.Clear();
        Assert.Equal(SetupResult.Unavailable, await Switch(Service(store: new FullDisk()), true));
        Assert.Equal((null, "write remove"), (_list.Held, string.Join(' ', _list.Did)));
    }

    /// <summary>C2-R4: no line holds the path, which names the Windows user.</summary>
    [Fact]
    public void No_line_of_the_log_holds_the_path()
    {
        var entry = Entry();
        Assert.True(entry.Set(true));
        Assert.True(entry.Set(false));
        foreach (var refuses in new Exception[] { new UnauthorizedAccessException(Here), new System.Security.SecurityException(Here), new IOException(Here) })
        {
            _list.Refuses = refuses;
            Assert.False(entry.Set(true));
        }
        Assert.False(Entry(Path.Combine(Path.GetDirectoryName(Here)!, "other.exe")).Set(true));
        Assert.False(Entry(Program("Built")).Set(true));
        Assert.Equal(
        [
            "Start with Windows: the entry was written.", "Start with Windows: the entry was removed.",
            "Start with Windows: the entry could not be written (UnauthorizedAccessException).", "Start with Windows: the entry could not be written (SecurityException).",
            "Start with Windows: the entry could not be written (IOException).", "Start with Windows: the entry was not written, this program can't be started that way.",
            "Start with Windows: the entry was not written, this wayPoint is not installed.",
        ], _log);
    }

    [Fact]
    public async Task A_refusal_says_so_in_the_rows_sentence()
    {
        var setup = Service();
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        context.Response.Body = new MemoryStream();
        await SetupAnswers.Told(setup, null, SetupResult.NotInWindows).ExecuteAsync(context);
        context.Response.Body.Position = 0;
        var error = (await JsonDocument.ParseAsync(context.Response.Body)).RootElement.GetProperty("error");
        Assert.Equal((503, "wayPoint couldn't set this in Windows. Nothing was changed. Try again."), (context.Response.StatusCode, error.GetProperty("message").GetString()));
    }
}
