using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using WayPoint.App;
using WayPoint.Core.Notifications;
using WayPoint.Core.Outside;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Replay;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Plugins;

namespace WayPoint.Tests.Plugins;

/// <summary>K24b, what needs no flight: the invented services are not the real ones by another name, keep their own pace, and none of them ships.</summary>
public sealed class ExampleShapeTests
{
    internal static PluginManifest ManifestOf(string id) => BuiltIn.All.Select(make => make().Manifest).Single(m => m.Id == id);

    // ---- Risk 3, X34 ----

    private sealed class Counted(Func<DateTimeOffset> now) : HttpMessageHandler
    {
        public List<(string Host, DateTimeOffset At)> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            lock (Asked) Asked.Add((request.RequestUri!.Host, now()));
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("{}") });
        }
    }

    /// <summary>The feeds of the program's network and of the invented one, as each declares it, asked far too often on one clock.</summary>
    [Fact]
    public async Task Each_network_s_feed_is_read_at_the_pace_that_network_declares()
    {
        var clock = new ManualClock();
        PluginManifest vatsim = ManifestOf("vatsim"), net = new ExampleNet().Manifest;
        var calls = new OutsideCalls(null, clock, _ => { }, PluginRegistry.SitesDeclaredBy([.. BuiltIn.All, () => new ExampleNet()]));
        var server = new Counted(clock.GetUtcNow);
        var outside = PluginOutside.Through(new(new OutsideHandler(calls, clock, server)), calls.Sites, "1.0.0");
        List<Task> asked = [];
        for (var second = 0; second < 300; second++)
        {
            if (second % 5 == 0)
            {
                asked.Add(outside.For(vatsim).GetAsync("https://data.vatsim.net/v3/vatsim-data.json", default));
                asked.Add(outside.For(net).GetAsync($"https://{ExampleNet.Host}/online", default));
            }
            clock.Advance(TimeSpan.FromSeconds(1));
        }
        await Task.WhenAll(asked);
        foreach (var (host, gap) in new[] { ("data.vatsim.net", 15), (ExampleNet.Host, 60) })
        {
            var times = server.Asked.Where(a => a.Host == host).Select(a => a.At).ToList();
            // Those that wait at the end go out at its last second.
            Assert.InRange(times.Count, 300 / gap, 300 / gap + 1);
            Assert.All(times.Zip(times.Skip(1)), t => Assert.True(t.Second - t.First >= TimeSpan.FromSeconds(gap), $"{host}: {t.First:T} and {t.Second:T}"));
        }
    }

    // ---- Risk 6, X2 and K24b.4 ----

    /// <summary>"Example Air" is no such name: the example flight that ships with the program flies for it.</summary>
    private static readonly Regex Invented = new("Example Net|Example Planner|exampleair|exampleplanner|examplenet", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [Fact]
    public void No_source_of_the_product_names_an_invented_service()
    {
        // The page's own tests lie beside it and are no part of it: they may use the names.
        var source = Path.Combine(PluginScanTests.Root(), "src");
        var files = Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories)
            .Where(f => !Regex.IsMatch(Path.GetRelativePath(source, f), @"(^|[\\/])(bin|obj|node_modules|dist)[\\/]|\.test\.tsx?$")).ToList();
        Assert.Contains(files, f => f.EndsWith("Scenarios.cs"));
        Assert.Contains(files, f => f.EndsWith("App.tsx"));
        Assert.Empty(files.Where(f => Invented.IsMatch(Path.GetFileName(f)) || Holds(f)).Select(f => Path.GetRelativePath(source, f)));
    }

    [Fact]
    public void No_built_file_of_the_program_holds_an_invented_service()
    {
        var folder = BuildOutputTests.AppFolder();
        var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToList();
        foreach (var name in new[] { "WayPoint.Core.dll", "WayPoint.Plugins.dll", "WayPoint.App.dll" }) Assert.Contains(files, f => Path.GetFileName(f) == name);
        Assert.Empty(files.Where(f => Invented.IsMatch(Path.GetFileName(f)) || Holds(f)).Select(f => Path.GetRelativePath(folder, f)));
        // The same look finds them where they are.
        Assert.True(Holds(typeof(ExampleNet).Assembly.Location));
    }

    /// <summary>As a name in the code and as a text of it: the one is kept in bytes, the other in two for a letter, from an even place or an odd one.</summary>
    private static bool Holds(string file)
    {
        var bytes = File.ReadAllBytes(file);
        return Invented.IsMatch(Encoding.Latin1.GetString(bytes)) || Invented.IsMatch(Encoding.Unicode.GetString(bytes))
            || bytes.Length > 1 && Invented.IsMatch(Encoding.Unicode.GetString(bytes, 1, bytes.Length - 1));
    }

    // ---- Risk 7 ----

    private static readonly (string Real, IPlugin Invented, Type Role)[] Pairs =
        [("vamsys", new ExampleAir(), typeof(IAirline)), ("simbrief", new ExamplePlanner(), typeof(IPlanSource)), ("vatsim", new ExampleNet(), typeof(IFlyingNetwork))];

    /// <summary>The parts of a role that a plugin has: those its contract lets out and it does not.</summary>
    internal static List<string> Parts(IPlugin plugin, Type role)
    {
        var map = plugin.GetType().GetInterfaceMap(role);
        return map.InterfaceMethods.Zip(map.TargetMethods).Where(m => !m.First.IsAbstract && m.Second.DeclaringType != role).Select(m => m.First.Name).ToList();
    }

    [Fact]
    public void The_invented_services_are_not_shaped_as_the_real_ones()
    {
        foreach (var (real, invented, role) in Pairs)
        {
            var (theirs, own) = (BuiltIn.All.Select(m => m()).Single(p => p.Manifest.Id == real), invented.Manifest);
            var optional = role.GetMethods().Where(m => !m.IsAbstract).Select(m => m.Name).ToList();
            var parts = Parts(invented, role);
            Assert.NotEmpty(optional.Except(parts));
            // Every contract beside its role that the real one fills, every page, press, sign-in and place to plan, is absent.
            Assert.Equal([role], invented.GetType().GetInterfaces().Where(i => typeof(IRole).IsAssignableFrom(i) && i != typeof(IRole)));
            Assert.DoesNotContain(invented.GetType().GetInterfaces(), typeof(IAct).IsAssignableFrom);
            Assert.True(own.Capabilities.Count < theirs.Manifest.Capabilities.Count, real);
            Assert.Null(own.SignIn);
            Assert.Null(own.Planning);
            Assert.All(own.Sites, s => Assert.Equal(SiteUse.Calls, s.Use));
            // No account of one is of the other's kind and form.
            foreach (var a in own.Settings) Assert.DoesNotContain(theirs.Manifest.Settings, b => a.Kind == b.Kind && a.Shapes.Intersect(b.Shapes).Any());
        }
        // An id of the one is none of the other's.
        var (net, vatsim) = (new ExampleNet().Manifest, ManifestOf("vatsim"));
        Assert.True(SettingCheck.IsMember(net, new(ExampleRun.Member)));
        Assert.True(SettingCheck.IsMember(vatsim, new(PinnedWeb.Member)));
        Assert.False(SettingCheck.IsMember(vatsim, new(ExampleRun.Member)));
        Assert.False(SettingCheck.IsMember(net, new(PinnedWeb.Member)));
        // Another pace, and other names of the stations.
        Assert.Equal((60d, 15d), (net.Sites.Single(s => s.Key == "ExampleFeed").Gap.TotalSeconds, vatsim.Sites.Single(s => s.Key == "VatsimFeed").Gap.TotalSeconds));
        IFlyingNetwork mine = new ExampleNet(), real2 = (IFlyingNetwork)BuiltIn.All.Select(m => m()).Single(p => p.Manifest.Id == "vatsim");
        Assert.Equal((NetworkStationKind.Tower, NetworkStationKind.Other), Kinds("Tower XEXA"));
        Assert.Equal((NetworkStationKind.Other, NetworkStationKind.Tower), Kinds("XEXA_TWR"));

        (NetworkStationKind, NetworkStationKind) Kinds(string station) =>
            (mine.KindOf(station).Is(out var a) ? a : NetworkStationKind.Other, real2.KindOf(station).Is(out var b) ? b : NetworkStationKind.Other);
    }
}
