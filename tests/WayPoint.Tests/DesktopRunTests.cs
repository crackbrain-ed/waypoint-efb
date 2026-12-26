using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The program itself, on the fake source, with a data folder and a port of its own.</summary>
[Collection(WebView2Tests.Shown)]
public sealed class DesktopRunTests : IDisposable
{
    private readonly TempFolder _folder = new(browser: true);

    public void Dispose() => _folder.Dispose();

    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(IntPtr window, int command);

    private Process Start(int port, string? fixture = null, params string[] more)
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "WayPoint.App.exe")) { UseShellExecute = false };
        foreach (var arg in new[] { "--sim", "fake", "--fixture", fixture ?? ExamplePath, "--data", _folder.Path, "--port", port.ToString() }.Concat(more))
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

    /// <summary>C1-R1: the whole program with "Close to the tray" off: a flight keeps it running, and without one a close ends it as Exit does.</summary>
    [RuntimeFact]
    public async Task With_the_tray_off_a_close_keeps_a_flight_and_ends_wayPoint_without_one()
    {
        // A sim that says nothing, so the only flight is the one that is dispatched here.
        var quiet = Path.Combine(_folder.Path, "quiet.jsonl");
        File.WriteAllLines(quiet, File.ReadLines(ExamplePath).Take(2));
        var port = FreePort();
        using var app = Start(port, quiet);
        try
        {
            var window = await Window(app);
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
            async Task<JsonElement> Send(string path, object body)
            {
                using var answer = await http.PostAsJsonAsync(path, body);
                Assert.True(answer.IsSuccessStatusCode, $"{path}: {await answer.Content.ReadAsStringAsync()}");
                return await answer.Content.ReadFromJsonAsync<JsonElement>();
            }
            async Task<string?> Version() => (await http.GetFromJsonAsync<JsonElement>("api/setup")).GetProperty("version").GetString();
            Assert.False((await Send("api/setup/window", new { closeToTray = false, version = await Version() })).GetProperty("window").GetProperty("closeToTray").GetBoolean());
            await Send("api/setup/notifications/sound", new { on = false, version = await Version() });
            var id = (await Send("api/flights", new { scenario = "justFly", from = "XEXA" })).GetProperty("flight").GetProperty("id").GetString();

            Assert.True(app.CloseMainWindow());
            await DesktopRig.Until(() => !DesktopRig.IsWindowVisible(window), "the window to hide");
            // With the sound off the tray's words go the way of the notifications, which a test run writes to its log.
            string Log()
            {
                using var file = new StreamReader(new FileStream(Path.Combine(_folder.Path, "replay", "logs", "waypoint.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                return file.ReadToEnd();
            }
            await DesktopRig.Until(() => Log().Contains("Notification (Tray): wayPoint | wayPoint is still at work, so it keeps running in the tray. Exit from its icon there."), "the sentence");
            await Send($"api/flights/{id}/cancel", new { });
            Assert.False(app.HasExited);

            using (var second = Start(port, quiet)) await second.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            await DesktopRig.Until(() => DesktopRig.IsWindowVisible(window), "the window back");
            Assert.True(app.CloseMainWindow());
            await app.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(60));
            Assert.Equal(0, app.ExitCode);
        }
        finally
        {
            if (!app.HasExited) app.Kill(entireProcessTree: true);
            app.WaitForExit(10000);
        }
    }

    /// <summary>C2.4: with --tray everything runs and no window is made, until the pilot opens it.</summary>
    [RuntimeFact]
    public async Task With_the_tray_switch_it_starts_without_a_window_and_opens_it_when_asked()
    {
        var port = FreePort();
        using var app = Start(port, null, "--tray");
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
            string Log()
            {
                using var file = new StreamReader(new FileStream(Path.Combine(_folder.Path, "replay", "logs", "waypoint.log"), FileMode.OpenOrCreate, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                return file.ReadToEnd();
            }
            await DesktopRig.Until(() => Directory.Exists(Path.Combine(_folder.Path, "replay", "logs")) && Log().Contains("Started at"), "the start");
            await Task.Delay(3000);
            app.Refresh();
            Assert.Equal((false, IntPtr.Zero), (app.HasExited, app.MainWindowHandle));
            Assert.False(Directory.Exists(Path.Combine(_folder.Path, "replay", "app-profile")));
            using (var state = await http.GetAsync("api/state")) Assert.Equal(HttpStatusCode.OK, state.StatusCode);

            // As Open in the tray: a second start asks for the same.
            using (var second = Start(port)) await second.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            var window = await Window(app);
            Assert.True(app.CloseMainWindow());
            await DesktopRig.Until(() => !DesktopRig.IsWindowVisible(window), "the window to hide");
            Assert.False(app.HasExited);
            // A window opened later is no part of the start.
            Assert.DoesNotContain("Start: window shown", Log());
        }
        finally
        {
            app.Kill(entireProcessTree: true);
            app.WaitForExit(10000);
        }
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
