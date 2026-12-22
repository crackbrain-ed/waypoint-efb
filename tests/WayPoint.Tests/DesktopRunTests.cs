using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The program itself, on the fake source, with a data folder and a port of its own.</summary>
[Collection(WebView2Tests.Shown)]
public sealed class DesktopRunTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose()
    {
        try { _folder.Dispose(); }
        // The browser may still hold its profile for a moment.
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(IntPtr window, int command);

    private Process Start(int port)
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "WayPoint.App.exe")) { UseShellExecute = false };
        foreach (var arg in new[] { "--sim", "fake", "--fixture", ExamplePath, "--data", _folder.Path, "--port", port.ToString() })
            start.ArgumentList.Add(arg);
        return Process.Start(start)!;
    }

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>The process's visible window, when its title is wayPoint.</summary>
    private static async Task<IntPtr> Window(Process app)
    {
        var handle = IntPtr.Zero;
        await DesktopRig.Until(() =>
        {
            app.Refresh();
            Assert.False(app.HasExited, "the program ended");
            handle = app.MainWindowHandle;
            return handle != IntPtr.Zero && app.MainWindowTitle == "wayPoint" && !DesktopRig.IsIconic(handle);
        }, "the window");
        return handle;
    }

    [RuntimeFact]
    public async Task The_window_opens_at_start_a_close_keeps_it_running_and_a_second_start_brings_it_back()
    {
        // Without the page the window would fall back, and the owner's real browser would open.
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot", "index.html")));
        var port = FreePort();
        using var app = Start(port);
        try
        {
            var window = await Window(app);
            Assert.True(app.CloseMainWindow());
            await DesktopRig.Until(() => !DesktopRig.IsWindowVisible(window), "the window to hide");
            using var http = new HttpClient();
            using (var state = await http.GetAsync($"http://127.0.0.1:{port}/api/state"))
                Assert.Equal(HttpStatusCode.OK, state.StatusCode);
            Assert.False(app.HasExited);

            async Task SecondStart()
            {
                using var second = Start(port);
                await second.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
                Assert.Equal(0, second.ExitCode);
                await DesktopRig.Until(() => DesktopRig.IsWindowVisible(window) && !DesktopRig.IsIconic(window), "the window back");
            }
            await SecondStart();
            ShowWindowAsync(window, 6);
            await DesktopRig.Until(() => DesktopRig.IsIconic(window), "minimised");
            await SecondStart();
            Assert.Equal(window, await Window(app));
        }
        finally
        {
            // Only the process this test started, with its own browser.
            app.Kill(entireProcessTree: true);
            app.WaitForExit(10000);
        }
    }
}
