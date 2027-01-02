using WayPoint.App;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Starting;

/// <summary>
/// Behaves as a tool might when asked to close. It shows its windows off the screen without taking the focus, says
/// "ready", and ends itself after a minute whatever happens.
/// </summary>
internal static class Program
{
    private sealed class Window : Form
    {
        public Window(bool taskbar)
        {
            // What it was started with, to be read from outside.
            Text = $"wayPoint test window [{Environment.GetCommandLineArgs().Length - 1}] {Environment.CurrentDirectory}";
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-20000, -20000);
            Size = new Size(200, 100);
            // Off the taskbar, a window gets a hidden owner.
            ShowInTaskbar = taskbar;
        }

        protected override bool ShowWithoutActivation => true;
    }

    private sealed class NoSim : ISimStart
    {
        public StartResult Start() => StartResult.NoFile;
    }

    /// <summary>Starts the named copy of this program with the real starter, says what came of it and ends.</summary>
    private static void StartOther(string executable)
    {
        const string Id = "example";
        var programs = new ProgramList([new(Id, "Example", Path.GetFileNameWithoutExtension(executable)) { Start = new(AfterSim: true, 1) }]);
        var starter = new WindowsToolStarter(SimSourceKind.Real, programs, _ => executable, new NoSim());
        Console.Out.WriteLine(starter.StartAsync(Id, CancellationToken.None).GetAwaiter().GetResult());
        Console.Out.Flush();
    }

    /// <summary>As wayPoint does it, without Windows' question: starts the helper beside this copy with the words it is given, and says its exit code.</summary>
    private static void StartHelper()
    {
        var helper = Path.Combine(AppContext.BaseDirectory, "WayPoint.CloseHelper.exe");
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(helper, Console.In.ReadLine()!) { UseShellExecute = false })!;
        process.WaitForExit();
        Console.Out.WriteLine(process.ExitCode);
        Console.Out.Flush();
    }

    /// <summary>Writes beside itself how it was started, and ends. No window.</summary>
    private static void Tell()
    {
        GetStartupInfo(out var start);
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        var file = Path.Combine(AppContext.BaseDirectory, "told.txt");
        File.WriteAllLines(file + ".new", [$"{((start.Flags & 1) != 0 ? start.Show : 0)}", Environment.CurrentDirectory, $"{self.Id}", $"{self.StartTime.ToFileTimeUtc()}",
            Environment.GetEnvironmentVariable("PATH") ?? "", Environment.ProcessPath!, .. Environment.GetCommandLineArgs()[1..]]);
        File.Move(file + ".new", file);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Size;
        public nint Reserved, Desktop, Title;
        public int X, Y, Width, Height, Columns, Rows, Fill, Flags;
        public short Show, MoreSize;
        public nint More, Input, Output, Error;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "GetStartupInfoW")]
    private static extern void GetStartupInfo(out StartupInfo start);

    [STAThread]
    private static void Main(string[] args)
    {
        var mode = args.Length > 0 ? args[0] : "normal";
        if (mode == "start")
        {
            StartOther(args[1]);
            return;
        }
        if (mode == "told")
        {
            Tell();
            return;
        }
        // The quiet copy has no window, whatever it is started with.
        if (File.Exists(Path.Combine(AppContext.BaseDirectory, "quiet")) && mode != "tray")
        {
            Environment.ExitCode = 3;
            return;
        }
        if (mode == "helper")
        {
            StartHelper();
            return;
        }
        using var end = new System.Threading.Timer(_ => Environment.Exit(0), null, TimeSpan.FromMinutes(1), Timeout.InfiniteTimeSpan);
        if (mode == "controls")
        {
            Application.Run(new Controls(args[1..]));
            return;
        }
        if (mode == "planted")
        {
            Planted.Run(args[1..]);
            return;
        }
        if (mode == "views")
        {
            Views.Run(args[1..]);
            return;
        }
        if (mode == "tray")
        {
            Ready();
            Application.Run(new ApplicationContext());
            return;
        }

        var main = new Window(taskbar: mode != "owned");
        var open = new List<Form> { main };
        if (mode == "two") open.Add(new Window(taskbar: true));
        var context = new ApplicationContext();
        foreach (var window in open)
            window.FormClosed += (_, _) =>
            {
                open.Remove(window);
                if (open.Count == 0) context.ExitThread();
            };

        void Question() => new Window(taskbar: false) { Text = "Sure?" }.ShowDialog(main);

        main.FormClosing += (_, e) =>
        {
            if (mode is "refuse" or "hide" or "question") e.Cancel = true;
            if (mode == "hide") main.Hide();
            if (mode == "question") main.BeginInvoke(Question);
        };
        foreach (var window in open.ToList()) window.Show();
        if (mode == "asking")
        {
            main.BeginInvoke(() =>
            {
                var dialog = new Window(taskbar: false) { Text = "Sure?" };
                dialog.Shown += (_, _) => Ready();
                dialog.ShowDialog(main);
            });
        }
        else main.BeginInvoke(Ready);
        Application.Run(context);
    }

    private static void Ready()
    {
        Console.Out.WriteLine("ready");
        Console.Out.Flush();
    }
}
