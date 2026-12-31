using System.Globalization;
using WayPoint.App;

/// <summary>
/// One exception nobody catches, in a program of its own. Run on the hidden desktop only: Windows Forms' real dialog comes
/// up, and the press on it is made here.
/// </summary>
internal static class CrashCase
{
    /// <param name="where">post or timer: on the windows' thread in its loop; before: on that thread outside its loop; background: on another thread.</param>
    /// <param name="watch">off: as the program was without CrashLine. on: with it. fails: with a log that can't be written.</param>
    /// <param name="press">continue or quit.</param>
    public static int Run(string folder, string where, string watch, string press)
    {
        var code = 3;
        var windows = new Thread(() =>
        {
            CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
            var log = new FileLog(folder);
            if (watch != "off") CrashLine.Watch(watch == "fails" ? _ => throw new IOException("The example disk is full.") : log.Write, quit: () => Console.WriteLine("quit is wanted"));
            Console.WriteLine($"dpi {Application.SetHighDpiMode(HighDpiMode.PerMonitorV2)}");
            log.Write("Started at http://127.0.0.1:0/");
            var post = new WindowsFormsSynchronizationContext();
            using var timer = new System.Windows.Forms.Timer { Interval = 1 };
            switch (where)
            {
                case "before": throw new InvalidOperationException("example crash");
                case "background": new Thread(() => throw new InvalidOperationException("example crash")).Start(); break;
                case "post": post.Post(_ => throw new InvalidOperationException("example crash"), null); break;
                case "timer":
                    timer.Tick += (_, _) => { timer.Stop(); throw new InvalidOperationException("example crash"); };
                    timer.Start();
                    break;
            }
            new Thread(() => Press(press, post)) { IsBackground = true }.Start();
            Application.Run();
            log.Write("Stopped.");
            code = 0;
        });
        windows.SetApartmentState(ApartmentState.STA);
        windows.Start();
        windows.Join();
        return code;
    }

    /// <summary>Waits for the dialog, says what it shows, and presses in it.</summary>
    private static void Press(string press, SynchronizationContext windows)
    {
        for (var asked = false; !asked; Thread.Sleep(20))
            windows.Send(_ =>
            {
                if (Application.OpenForms.OfType<ThreadExceptionDialog>().FirstOrDefault(f => f.Visible) is not { } dialog) return;
                asked = true;
                Console.WriteLine($"dialog {string.Join(" / ", dialog.Controls.OfType<Control>().Where(c => c.Visible).Select(c => c.Text.ReplaceLineEndings(" ")))}");
                ((Button)(press == "quit" ? dialog.Controls.OfType<Button>().Single(b => b.DialogResult == DialogResult.Abort) : dialog.AcceptButton!)).PerformClick();
                if (press == "continue") windows.Post(_ => Application.Exit(), null);
            }, null);
    }
}
