using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Lock;
using WayPoint.Core.Report;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class ReportRoutesTests : IDisposable
{
    private const string Seen = "/api/report/crash/seen";
    private static string Facts(string kind, bool last = false) => $"/api/report/facts?kind={kind}{(last ? "&last=1" : "")}";
    private readonly TempFolder _folder = new();

    public void Dispose()
    {
        // The program's browser may still hold its profile for a moment.
        for (var left = 50; ; left--)
        {
            try { _folder.Dispose(); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (left == 0) return;
                Thread.Sleep(100);
            }
        }
    }

    /// <summary>A wayPoint whose log ends with a run that held these lines; with a phone signed in, when it has a PIN.</summary>
    private async Task<(Host Host, HttpClient Phone)> After(params string[] lines)
    {
        var log = new FileLog(_folder.Path);
        log.Write("Started at http://127.0.0.1:1/");
        foreach (var line in lines) log.Write(line);
        var pin = Pins.NewPin();
        var host = await Host.Start(new QuietSource(), folder: _folder, pin: pin);
        host.Http.DefaultRequestHeaders.Add("X-WayPoint-Token", await LockHostTests.Unlock(host, pin));
        await host.Ok("/api/settings/phone", new { on = true });
        var phone = host.PhoneClient();
        var token = (await (await phone.PostAsJsonAsync("/api/lock/unlock", new { pin })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        phone.DefaultRequestHeaders.Add("X-WayPoint-Token", token);
        return (host, phone);
    }

    private static async Task<IReadOnlyList<ReportFact>> Read(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<List<ReportFact>>())!;
    }

    private static async Task<bool> Crashed(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/state")).TryGetProperty("crashedLastTime", out var crashed) && crashed.GetBoolean();

    [Fact]
    public async Task A_problem_gets_every_fact_and_an_idea_the_version_alone()
    {
        var (host, phone) = await After("Stopped.");
        await using var _h = host;
        var facts = await Read(host.Http, Facts("problem"));
        Assert.Equal(new("version", "wayPoint", "1.0.8 (installer)"), facts[0]);
        Assert.Equal("PC", facts.Single(f => f.Id == "seenFrom").Text);
        Assert.Equal("phone or tablet", (await Read(phone, Facts("problem"))).Single(f => f.Id == "seenFrom").Text);
        foreach (var client in new[] { host.Http, phone })
            Assert.Equal([new("version", "wayPoint", "1.0.8 (installer)")], await Read(client, Facts("idea")));
        foreach (var path in new[] { "/api/report/facts", Facts("zorvak"), Facts("") })
        {
            using var refused = await host.Http.GetAsync(path);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }
    }

    [Fact]
    public async Task The_log_is_read_anew_each_time_and_last_is_the_run_before()
    {
        var (host, phone) = await After("Reading VATSIM failed: TimeoutException");
        await using var _h = host;
        var log = new FileLog(_folder.Path);
        log.Write("Started at http://127.0.0.1:2/");
        string[] Log(IReadOnlyList<ReportFact> facts) => facts.Where(f => f.Name == "Log").Select(f => f.Text["10:00:00 ".Length..]).ToArray();
        Assert.Empty(Log(await Read(phone, Facts("problem"))));
        log.Write("The settings file can't be written: IOException");
        Assert.Equal(["The settings file can't be written: IOException"], Log(await Read(phone, Facts("problem"))));
        Assert.Equal(["Reading VATSIM failed: TimeoutException"], Log(await Read(phone, Facts("problem", last: true))));
    }

    /// <summary>Sec16: marked values through the whole way, to a PC and to a phone.</summary>
    [Theory]
    [InlineData("vamsys-window-stopped.json")]
    [InlineData("starting-one-failed.json")]
    [InlineData("vamsys-jumpseat.json")]
    public async Task Nothing_personal_is_in_the_answer(string fixture)
    {
        var (host, phone) = await After(ReportFactsTests.MarkedLines);
        await using var _h = host;
        Assert.True(await Crashed(phone));
        var log = new FileLog(_folder.Path);
        foreach (var line in ReportFactsTests.MarkedLines) log.Write(line);
        // Only what is published here is shown from now on.
        await host.StopWorker();
        host.Hub.Publish(ReportFactsTests.Marked(fixture));
        foreach (var client in new[] { host.Http, phone })
            foreach (var last in new[] { false, true })
            {
                var facts = await Read(client, Facts("problem", last));
                ReportFactsTests.NoneOf(ReportFactsTests.Marks, facts);
                // The marked snapshot and the marked log are what was read.
                Assert.Contains("can't be read", facts.Single(f => f.Id == "shown").Text);
                Assert.Equal(8, facts.Count(f => f.Name == "Log"));
                ReportFactsTests.NoneOf(ReportFactsTests.Marks, await Read(client, Facts("idea", last)));
            }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_answer_on_one_screen_takes_the_crash_off_every_screen_for_good(bool onPhone)
    {
        var (host, phone) = await After("Crashed: System.InvalidOperationException: example crash");
        await using var _h = host;
        Assert.True(await Crashed(host.Http) && await Crashed(phone));
        // It stays over new states until it is answered.
        await host.Command((_, _) => true);
        Assert.True(await Crashed(host.Http));
        var page = host.Page();
        Assert.True((await page.Reader.ReadAsync()).CrashedLastTime);

        using (var answer = await (onPhone ? phone : host.Http).PostAsync(Seen, null)) Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        // A page that is open is told at once.
        Assert.False((await page.Reader.ReadAsync()).CrashedLastTime);
        host.Unpage(page);
        await host.Command((_, _) => true);
        host.Hub.Update = new(WayPoint.Core.Updates.UpdateState.Latest);
        Assert.False(await Crashed(host.Http) || await Crashed(phone));
        // The report that is written next still has that run's log.
        Assert.Contains(await Read(phone, Facts("problem", last: true)), f => f.Text.Contains("Crashed: System.InvalidOperationException"));
    }

    /// <summary>Sec1.</summary>
    [Fact]
    public async Task The_answer_to_the_crash_is_the_pages_own_only()
    {
        var (host, phone) = await After("Crashed: System.InvalidOperationException: example crash");
        await using var _h = host;
        async Task Nothing(HttpClient client, HttpStatusCode status, string code, Action<HttpRequestMessage>? change = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Seen) { Content = JsonContent.Create(new { }) };
            change?.Invoke(request);
            using var response = await client.SendAsync(request);
            Assert.Equal((status, code), (response.StatusCode, (await response.Content.ReadFromJsonAsync<JsonElement>()).Code()));
            Assert.True(host.Latest.CrashedLastTime);
        }
        await Nothing(host.Http, HttpStatusCode.Forbidden, "origin-refused", r => r.Headers.Add("Origin", "http://evil.example"));
        await Nothing(host.Http, HttpStatusCode.Forbidden, "host-refused", r => r.Headers.Host = $"evil.example:{host.Address.Port}");
        using var locked = host.PhoneClient();
        await Nothing(locked, HttpStatusCode.Unauthorized, "locked");
        using (var answer = await phone.PostAsync(Seen, null)) Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.False(host.Latest.CrashedLastTime);
    }

    /// <summary>Starts the program, runs the check once it answers, then has it crash or end.</summary>
    private async Task<int> Run(string order, Func<HttpClient, FileLog, Task> check)
    {
        var port = FreePort();
        var orders = Directory.CreateDirectory(Path.Combine(_folder.Path, $"orders-{port}")).FullName;
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "WayPoint.WindowRounds.exe")) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[]
        {
            "hidden", Path.Combine(AppContext.BaseDirectory, "WayPoint.App.exe"), "--sim", "fake", "--fixture", ExamplePath, "--port", $"{port}", "--data", _folder.Path,
        }) start.ArgumentList.Add(arg);
        start.Environment["WAYPOINT_TEST_UNSEEN_WINDOWS"] = "1";
        start.Environment["DOTNET_STARTUP_HOOKS"] = Path.Combine(AppContext.BaseDirectory, "WayPoint.WindowRounds.dll");
        start.Environment["WAYPOINT_TEST_ORDERS"] = orders;
        using var child = Process.Start(start)!;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var log = new FileLog(Path.Combine(_folder.Path, "replay"));
        Process? program = null;
        try
        {
            while (!log.Tail().Contains($"Started at http://127.0.0.1:{port}/")) await Task.Delay(100, limit.Token);
            // The orders are heard in the program alone, not in the launcher, which would crash too and leave it running.
            program = Process.GetProcessById(int.Parse(Path.GetFileName(Assert.Single(Directory.GetFiles(orders)))));
            _ = program.Handle;
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}/") };
            await check(http, log);
            File.WriteAllText(Path.Combine(orders, order), "");
            await child.WaitForExitAsync(limit.Token);
            Assert.True(program.HasExited);
            return child.ExitCode;
        }
        finally
        {
            // Only what this test started, when it did not end.
            if (!child.HasExited) child.Kill(entireProcessTree: true);
            // A launcher that ended first is no parent any more.
            if (program is { HasExited: false }) program.Kill(entireProcessTree: true);
            program?.Dispose();
        }
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    /// <summary>The tests in the real browser: they run in one of the lanes, as every test on the WebView2 runtime does.</summary>
    [Collection(WebView2Tests.Shown)]
    public sealed class InTheBrowser : IDisposable
    {
        /// <summary>The class's own data folder and program start.</summary>
        private readonly ReportRoutesTests _routes = new();
        public void Dispose() => _routes.Dispose();

        /// <summary>The program itself, on a desktop no screen shows: one start that crashes, and the next that says so.</summary>
        [RuntimeFact]
        public async Task The_start_after_a_crash_offers_the_report()
        {
            var crashed = await _routes.Run("crash", (_, _) => Task.CompletedTask);
            Assert.Equal(unchecked((int)0xE0434352), crashed);
            var ended = await _routes.Run("end", async (http, log) =>
            {
                Assert.True(await Crashed(http));
                Assert.Contains(await Read(http, Facts("problem", last: true)), f => f.Text.Contains("Crashed: System.InvalidOperationException"));
                Assert.DoesNotContain(await Read(http, Facts("problem")), f => f.Text.Contains("Crashed"));
                using (var answer = await http.PostAsync(Seen, null)) Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
                Assert.False(await Crashed(http));
            });
            Assert.Equal(0, ended);
            // Answered or not, the normal end is the last word.
            Assert.Equal(0, await _routes.Run("end", async (http, _) => Assert.False(await Crashed(http))));
        }
    }
}
