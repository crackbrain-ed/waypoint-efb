using System.Net;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.App;
using WayPoint.Core.Pages;
using WayPoint.Core.Setup;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace WayPoint.Tests;

/// <summary>How the full run is laid out: the browser tests one at a time, first, and everything else beside them.</summary>
public sealed class TestRunShapeTests
{
    private static readonly Assembly Tests = typeof(TestRunShapeTests).Assembly;

    private static IEnumerable<Type> RuntimeClasses() => Tests.GetTypes().Where(t => t.GetMethods()
        .Any(m => m.GetCustomAttribute<RuntimeFactAttribute>() is not null || m.GetCustomAttribute<RuntimeTheoryAttribute>() is not null));

    [Fact]
    public void Every_class_with_tests_on_the_real_browser_is_in_the_one_browser_collection()
    {
        var classes = RuntimeClasses().ToList();
        Assert.NotEmpty(classes);
        Assert.All(classes, c => Assert.Equal(WebView2Tests.Name,
            c.GetCustomAttributesData().SingleOrDefault(a => a.AttributeType == typeof(CollectionAttribute))?.ConstructorArguments[0].Value));
    }

    [Fact]
    public void Only_classes_with_tests_on_the_real_browser_wait_in_the_browser_collection()
    {
        var waiting = Tests.GetTypes().Where(t => t.GetCustomAttribute<CollectionAttribute>() is not null && t.GetCustomAttributesData()
            .Single(a => a.AttributeType == typeof(CollectionAttribute)).ConstructorArguments[0].Value as string == WebView2Tests.Name);
        Assert.Empty(waiting.Except(RuntimeClasses()));
    }

    [Fact]
    public void The_browser_collection_runs_beside_the_others_and_nothing_makes_the_whole_run_serial()
    {
        Assert.False(typeof(WebView2Tests).GetCustomAttribute<CollectionDefinitionAttribute>()!.DisableParallelization);
        var behaviour = Tests.GetCustomAttribute<CollectionBehaviorAttribute>();
        Assert.True(behaviour is null || (!behaviour.DisableTestParallelization && behaviour.MaxParallelThreads is 0 or < 0 or > 1));
        // No other collection of its own holds tests back.
        Assert.DoesNotContain(Tests.GetTypes(), t => t.GetCustomAttribute<CollectionDefinitionAttribute>() is { DisableParallelization: true });
    }

    [Fact]
    public void The_browser_collection_starts_first_and_the_others_keep_their_order()
    {
        var named = Tests.GetCustomAttributesData().Single(a => a.AttributeType == typeof(TestCollectionOrdererAttribute));
        Assert.Equal(typeof(BrowserTestsFirst).FullName, named.ConstructorArguments[0].Value);
        var assembly = new TestAssembly(Reflector.Wrap(Tests));
        var collections = new[] { "a", "b", WebView2Tests.Name, "c", "d" }
            .Select((name, i) => (ITestCollection)new TestCollection(assembly, null, name, new Guid(i + 1, 0, 0, new byte[8]))).ToList();
        var plain = new DefaultTestCollectionOrderer().OrderTestCollections(collections).Select(c => c.DisplayName).ToList();

        var ordered = new BrowserTestsFirst().OrderTestCollections(collections).Select(c => c.DisplayName).ToList();

        Assert.Equal(WebView2Tests.Name, ordered[0]);
        Assert.Equal(plain.Where(n => n != WebView2Tests.Name), ordered.Skip(1));
    }

    /// <summary>The whole ways run faster as one: the window's clock and timers, and the pages' timers. The program's own replay does not.</summary>
    [Fact]
    public async Task The_quick_clock_and_the_invented_pages_run_as_much_faster()
    {
        var clock = new QuickClock();
        var (from, count, real) = (clock.GetUtcNow(), clock.GetTimestamp(), System.Diagnostics.Stopwatch.StartNew());
        await Task.Delay(TimeSpan.FromSeconds(4), clock);
        var took = real.Elapsed;
        // A timer may be late on a busy PC, never early (but for the PC timer's own step).
        Assert.True(took >= TimeSpan.FromSeconds(4.0 / QuickClock.Times - 0.05), took.ToString());
        Assert.True(clock.GetUtcNow() - from >= took * QuickClock.Times, "the clock kept up with the wait");
        Assert.True(clock.GetElapsedTime(count) >= took * QuickClock.Times, "the count kept up with the wait");

        async Task<string> Form(double faster)
        {
            await using var pages = new FakeBookingPages(Path.Combine(AppContext.BaseDirectory, "fixtures", "vamsys-page"), "ok",
                () => Support.T0, (_, _) => { }, faster);
            using var http = new HttpClient { BaseAddress = pages.Start() };
            return await http.GetStringAsync("/phoenix/flight-center/dispatch/12/101");
        }
        Assert.Contains($"wait(f, ms / {QuickClock.Times})", await Form(QuickClock.Times));
        Assert.DoesNotContain("window.setTimeout =", await Form(1));
    }

    /// <summary>The tests that move the windows' clock go one look at a time, and take it to be the same for every window.</summary>
    [Fact]
    public void All_windows_look_as_often()
    {
        Type[] windows =
        [
            typeof(WayPoint.Core.Plans.PlanWindow), typeof(WayPoint.Core.Network.FilingWindow), typeof(WayPoint.Core.Booking.BookingWindow),
            typeof(WayPoint.Core.Booking.JumpseatWindow), typeof(WayPoint.Core.Booking.Lists.AirlineListWindow),
            typeof(WayPoint.Core.Events.AirlineEventsWindow), typeof(WayPoint.Core.Pages.SiteSessions),
        ];
        Assert.All(windows, w => Assert.Equal(ManualClock.Look, w.GetField("Every",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.GetValue(null)));
    }

    /// <summary>X0.2: tests that run side by side take a free port each and a temp folder of their own.</summary>
    [Fact]
    public async Task Tests_side_by_side_share_no_port_and_no_data_folder()
    {
        await using var first = await LocalPages.Start();
        await using var second = await LocalPages.Start();
        Assert.All(new[] { first.Origin, second.Origin }, o => Assert.True(IPAddress.IsLoopback(IPAddress.Parse(o.Host)) && o.Port > 0));
        Assert.NotEqual(first.Origin.Port, second.Origin.Port);

        using var one = new TempFolder();
        using var two = new TempFolder();
        Assert.NotEqual(one.Path, two.Path);
        Assert.All(new[] { one.Path, two.Path }, p =>
        {
            Assert.StartsWith(Path.GetFullPath(Path.GetTempPath()), Path.GetFullPath(p), StringComparison.OrdinalIgnoreCase);
            Assert.Empty(Directory.EnumerateFileSystemEntries(p));
        });

        // No test listens on a port it names, or keeps its data in a temp folder of a fixed name.
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        Assert.NotNull(root);
        var fixedPort = new Regex(@"(Listen|TcpListener|HttpListener)\s*\(\s*IPAddress\.\w+\s*,\s*[1-9]|UseUrls\s*\(|Prefixes\.Add\s*\(\s*""http://[^""]*:[1-9]");
        var fixedFolder = new Regex(@"GetTempPath\(\)\s*,\s*""");
        var sources = Directory.GetFiles(Path.Combine(root.FullName, "tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.EndsWith(nameof(TestRunShapeTests) + ".cs"))
            .ToList();
        Assert.NotEmpty(sources);
        Assert.DoesNotContain(sources, f => fixedPort.IsMatch(File.ReadAllText(f)));
        Assert.DoesNotContain(sources, f => fixedFolder.IsMatch(File.ReadAllText(f)));
    }
}

/// <summary>X0.1: a browser test leaves nothing behind for the next one.</summary>
[Collection(WebView2Tests.Name)]
public sealed class BrowserStartsCleanTests
{
    private const string Eval = "function (command) { return eval(command.js); }";

    private static async Task<string> Js(IPageWindow window, string js)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            var answer = await window.AskAsync(JsonSerializer.Serialize(new { js }), false);
            if (answer?.Json is not null) return answer.Json;
            Assert.True(DateTime.UtcNow < until, "no answer from the page");
            await Task.Delay(50);
        }
    }

    [RuntimeFact]
    public async Task Two_browser_tests_in_a_row_start_clean()
    {
        // One page server for both, so the second browser is asked about the very address the first one stored for.
        await using var pages = await LocalPages.Start();
        for (var test = 0; test < 2; test++)
        {
            // What each browser test has of its own: a temp folder, a UI thread and a host on that folder.
            var folder = new TempFolder();
            var ui = new UiThread();
            try
            {
                var host = new WebViewPageHost(folder.Path, ui.Post, new RecordingUrlOpener(), localOnly: true);
                var window = host.Open(new("Test", pages.Origin, new PageRules([pages.Origin]), Eval), _ => { });
                Assert.Equal("\"\"", await Js(window, "document.cookie"));
                Assert.Equal("0", await Js(window, "localStorage.length + sessionStorage.length"));

                // What a test leaves: a cookie that would last, as a sign-in's does, and stored values.
                await Js(window, "document.cookie = 'left=1; max-age=3600'; localStorage.setItem('left', '1'); sessionStorage.setItem('left', '1'); 1");
                Assert.Contains("left=1", await Js(window, "document.cookie"));
                await Task.Delay(1000);
                ui.Run(() => { host.Dispose(); return 0; });
            }
            finally
            {
                ui.Dispose();
                try { folder.Dispose(); }
                // The browser may still hold its profile for a moment.
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
    }
}
