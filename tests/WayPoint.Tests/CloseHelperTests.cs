using System.Diagnostics;
using System.Text.RegularExpressions;
using WayPoint.App;

namespace WayPoint.Tests;

/// <summary>
/// The helper itself, without administrator rights and without Windows' question, on windows of the test program only. A copy
/// of it lies in a folder of this run's own, beside a stand-in that has wayPoint's file name.
/// </summary>
[Collection(WindowsProgramTests.Name)]
public sealed class CloseHelperTests : IDisposable
{
    private static readonly string Built = Path.Combine(AppContext.BaseDirectory, CloseHelperFile.Name);
    private readonly TempFolder _temp = new();
    private string _folder => _temp.Path;
    private readonly List<Process> _started = [];

    public CloseHelperTests()
    {
        OwnTestWindow.NoneOpen();
        Assert.True(File.Exists(Built), "This build holds no helper: see CloseHelper.targets for the compiler it needs.");
        File.Copy(Built, Copied);
        foreach (var end in new[] { ".exe", ".dll", ".runtimeconfig.json" })
            File.Copy(Path.Combine(AppContext.BaseDirectory, OwnTestWindow.Built + end),
                Path.Combine(_folder, end == ".exe" ? "WayPoint.App.exe" : OwnTestWindow.Built + end));
    }

    private string Copied => Path.Combine(_folder, CloseHelperFile.Name);

    public void Dispose()
    {
        foreach (var process in _started) OwnTestWindow.End(process);
        _temp.Dispose();
    }

    private Process Run(string exe, string words)
    {
        var process = Process.Start(new ProcessStartInfo(exe, words) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false })!;
        _started.Add(process);
        return process;
    }

    private async Task<(Process Process, ToClose Named)> Window(string mode = "normal")
    {
        var process = Run(OwnTestWindow.Exe, mode);
        Assert.Equal("ready", await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)));
        return (process, CloseHelperFile.Named(process.Id)!.Value);
    }

    /// <summary>Has the stand-in for wayPoint start the helper; the exit code says that it ended by itself.</summary>
    private async Task<string?> AskedByWayPoint(Func<ToClose, string> words)
    {
        var parent = Run(Path.Combine(_folder, "WayPoint.App.exe"), "helper");
        await parent.StandardInput.WriteLineAsync(words(CloseHelperFile.Named(parent.Id)!.Value));
        return await parent.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20));
    }

    /// <summary>The planted windows still there, by handle, once all that was posted to them is done.</summary>
    private static async Task<Dictionary<nint, string>> Left(Process planted)
    {
        await planted.StandardInput.WriteLineAsync("left");
        var line = (await planted.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)))!;
        return line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w.Split(':')).ToDictionary(w => nint.Parse(w[1]), w => w[0]);
    }

    private static string List(ToClose self, params ToClose[] programs) => CloseHelperFile.Words(self, programs);

    [Fact]
    public async Task Each_program_named_by_wayPoint_closes_and_no_other()
    {
        var (one, first) = await Window();
        var (two, second) = await Window("two");
        var (other, _) = await Window();
        Assert.Equal("0", await AskedByWayPoint(self => List(self, first, second)));
        Assert.True(one.WaitForExit(20_000) && two.WaitForExit(20_000));
        Assert.False(other.HasExited);
    }

    /// <summary>A visible window without a size still gets the close: some programs take theirs through one.</summary>
    [Fact]
    public async Task Exactly_the_windows_wayPoint_lists_are_asked_by_the_helper_and_an_empty_or_hidden_one_is_not()
    {
        string[] seen = ["titled", "untitled", "minimised", "frameless", "tool", "owned", "alike", "flat", "thin"], unseen = ["hidden", "empty"];
        var (process, named) = await Window("planted " + string.Join(' ', unseen.Concat(seen)));
        var all = await Left(process);
        Assert.Equal(seen.Order(), ToolProcess.Windows(process, ToolProcess.ProcessOf).Windows.Select(w => all[w]).Order());
        Assert.Equal("0", await AskedByWayPoint(self => List(self, named)));
        Assert.Equal(unseen.Order(), (await Left(process)).Values.Order());
    }

    [Fact]
    public async Task A_program_whose_id_start_or_path_differs_or_that_asks_something_stays_open_and_the_rest_closes()
    {
        var (one, first) = await Window();
        var (two, second) = await Window();
        var (asking, third) = await Window("asking");
        var (unseen, fourth) = await Window("planted titled question");
        var (last, right) = await Window();
        Assert.Equal("0", await AskedByWayPoint(self => List(self, first with { Id = second.Id }, first with { MadeAt = first.MadeAt + 1 },
            second with { Path = second.Path + "x" }, second with { Path = second.Path[..^1] }, third, fourth, right)));
        // Closed last, so the others had their turn before it.
        Assert.True(last.WaitForExit(20_000));
        Assert.False(one.HasExited || two.HasExited || asking.HasExited);
        // A question counts also where its window is Windows' own empty one.
        Assert.Equal(["question", "titled"], (await Left(unseen)).Values.Order());
    }

    [Fact]
    public async Task A_strangers_call_is_refused_whatever_it_says_of_itself()
    {
        var (window, named) = await Window();
        var self = CloseHelperFile.Named(Environment.ProcessId)!.Value;
        // This test is no wayPoint: refused with its own id, and with that of a program that has wayPoint's name and place.
        var parent = Run(Path.Combine(_folder, "WayPoint.App.exe"), "helper");
        foreach (var caller in new[] { self, CloseHelperFile.Named(parent.Id)!.Value })
        {
            var helper = Run(Copied, List(caller, named));
            Assert.True(helper.WaitForExit(20_000));
            Assert.Equal(1, helper.ExitCode);
        }
        // The real caller with another start: an id that passed on.
        Assert.Equal("1", await AskedByWayPoint(caller => List(caller with { MadeAt = caller.MadeAt - 1 }, named)));
        Assert.False(window.HasExited);
    }

    [Fact]
    public async Task A_list_that_is_not_whole_closes_nothing()
    {
        var (window, named) = await Window();
        foreach (var broken in new Func<string, string>[]
        {
            list => list + " x", list => list + " 5:6", list => list + " 5:6:\"\"", list => list + " 5:6:\"open", list => list + " 99999999999:6:\"x\"",
            list => list + string.Concat(Enumerable.Repeat(" 5:6:\"x\"", 16)), list => list.Replace("\" ", "\""), list => list[..list.IndexOf(' ')],
        })
            Assert.Equal("1", await AskedByWayPoint(self => broken(List(self, named) + " 5:6:\"x\"")));
        Assert.False(window.HasExited);
    }

    [Fact]
    public void The_file_is_held_unchanged_until_it_has_started()
    {
        var digest = CloseHelperFile.Digest;
        using (var held = CloseHelperFile.Held(Copied, digest)!)
        {
            Assert.Equal(Copied, held.Path, ignoreCase: true);
            Assert.ThrowsAny<IOException>(() => File.OpenWrite(Copied).Dispose());
            Assert.ThrowsAny<IOException>(() => File.Move(Copied, Copied + ".old"));
            Assert.ThrowsAny<Exception>(() => File.Delete(Copied));
            Assert.ThrowsAny<IOException>(() => Directory.Move(_folder, _folder + "-old"));
            // Held, it still starts; without a list it does nothing.
            var helper = Run(held.Path, "");
            Assert.True(helper.WaitForExit(20_000));
            Assert.Equal(1, helper.ExitCode);
        }
        var bytes = File.ReadAllBytes(Built);
        bytes[^1] ^= 1;
        var changed = Path.Combine(_folder, "changed.exe");
        File.WriteAllBytes(changed, bytes);
        Assert.Null(CloseHelperFile.Held(changed, digest));
        Assert.Null(CloseHelperFile.Held(Built, null));
        Assert.Null(CloseHelperFile.Held(Path.Combine(_folder, "missing.exe"), digest));
    }

    [Fact]
    public void The_program_loads_only_what_Windows_takes_from_its_own_folder_and_asks_for_no_rights_itself()
    {
        var text = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(Built));
        Assert.Equal(["kernel32.dll", "ntdll.dll", "user32.dll"], Regex.Matches(text, @"[\w.-]+\.dll", RegexOptions.IgnoreCase).Select(m => m.Value).Distinct().Order());
        Assert.Contains("level=\"asInvoker\"", text);
    }

    [Fact]
    public void The_helper_can_only_ask_and_only_the_one_beside_wayPoint_is_started()
    {
        var root = BuildOutputTests.Root();
        // From wayPoint's own folder, and compared with the digest this build carries.
        Assert.Contains("Held(System.IO.Path.Combine(AppContext.BaseDirectory, Name), Digest)",
            File.ReadAllText(Path.Combine(root, "src", "WayPoint.App", "CloseHelperFile.cs")));
        // No kill in the helper, no task, no service, no other program: these are all its calls.
        Assert.Equal(["CloseHandle", "CompareStringOrdinal", "EnumWindows", "ExitProcess", "GetClassNameW", "GetCommandLineW", "GetCurrentProcess", "GetProcessTimes",
            "GetWindow", "GetWindowThreadProcessId", "IsWindowEnabled", "IsWindowVisible", "NtQueryInformationProcess", "OpenProcess", "PostMessageW",
            "QueryFullProcessImageNameW", "SetDefaultDllDirectories", "WaitForSingleObject"],
            Regex.Matches(File.ReadAllText(Path.Combine(root, "src", "WayPoint.CloseHelper", "close-helper.c")), @"(?m)^API\([^)]+\) (\w+)").Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal));
    }
}
