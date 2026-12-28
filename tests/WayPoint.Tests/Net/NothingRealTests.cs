using System.Collections;
using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using WayPoint.App;
using WayPoint.Core.Apps;
using WayPoint.Core.Closing;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Notifications;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Starting;
using WayPoint.Core.Tracking;
using WayPoint.Core.Updates;

namespace WayPoint.Tests.Net;

/// <summary>An evening reaches no real program, no site, no window and no file but those it was given.</summary>
public sealed class NothingRealTests
{
    /// <summary>Dispatched, booked, planned, filed, every program started, connected, and stopped at the gate.</summary>
    private const string ToTheGate = """
        run     to-the-gate
        start   scenario=airlineOnline
        flight  none
        pilot   script
        limit   225
        at 5    pilot press Dispatch from=XEXA to=XEXB
        at 150  pilot press "Stop Dispatch"
        end     skipped by 155
        """;

    private static readonly string Installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "wayPoint");

    private static bool In(string path, string folder) => path.Contains(folder, StringComparison.OrdinalIgnoreCase);

    [Fact]
    public async Task An_evening_reaches_its_own_port_and_its_own_folder_and_nothing_else()
    {
        var real = new DirectoryInfo(Installed);
        var before = Listed(real);
        using var wire = new Wire();
        LiveCore? core = null;
        var own = "";
        List<string> strangers = [], places = [];

        var run = await EveningRun.Play(Script.Read(ToTheGate, "to-the-gate"), each: (evening, step) =>
        {
            core = evening.Copies[0].Core!;
            if (step == 145)
            {
                var held = new Held(core, core.Asks);
                strangers.AddRange(held.Strangers);
                places.AddRange(held.Places);
                own = evening.World.Pc.Folder.Path;
            }
            return Task.CompletedTask;
        });

        Assert.True(run.Wrong.Count == 0 && run.Hung is null, RunReport.Of(run));
        // It did have to do with all of them, or this shows nothing.
        Assert.Superset(new HashSet<string> { "airline", "network", "planner", "weather", "client", "msfs", "progClient", "progTracker", "pegasus" }, run.World.Ledger.All.Select(e => e.On).ToHashSet());
        // This stands for a count of windows too: whatever could open one is a class of the program, and none of them is held.
        Assert.Empty(strangers);
        Assert.Contains(places, p => In(p, own));
        Assert.DoesNotContain(places, p => In(p, real.FullName));
        Assert.Contains($"127.0.0.1:{core!.Port}", wire.Asked);
        Assert.Equal([$"127.0.0.1:{core.Port}"], wire.Asked.Distinct());
        // The installed program writes there itself while it runs. What this core holds was looked at above all the same.
        if (!Process.GetProcesses().Any(p => p.ProcessName.StartsWith("WayPoint", StringComparison.OrdinalIgnoreCase))) Assert.Equal(before, Listed(real));
    }

    [Fact]
    public async Task A_stand_in_that_asks_a_real_site_is_seen()
    {
        using var wire = new Wire();
        using var http = new HttpClient();
        using var stop = new CancellationTokenSource();
        // Seen as soon as the name is asked for, and then no request goes out.
        wire.Heard = stop.Cancel;
        await Assert.ThrowsAnyAsync<Exception>(() => http.GetAsync(new UriBuilder { Host = "localhost", Port = 9 }.Uri, stop.Token));
        // A name the PC knows itself: none is asked for outside.
        Assert.Contains("localhost", wire.Asked);
    }

    public static TheoryData<string, string> Real => new()
    {
        { "a tool", nameof(ProcessWatch) }, { "a web client", "HttpClient" + "Handler" }, { "a method", $"{nameof(BackupService)}.{nameof(BackupService.OpenInExplorer)}" },
        { "the registry", nameof(WindowsRegistry) }, { "the apps", nameof(WindowsAppSources) }, { "the versions", nameof(WindowsAppVersions) }, { "the start of the sim", nameof(WindowsSimStart) },
    };

    [Theory]
    [MemberData(nameof(Real))]
    public void A_real_tool_in_a_core_is_seen(string what, string seen)
    {
        using var web = new HttpClient();
        object tool = what switch
        {
            "a tool" => new ProcessWatch(_ => null), "a web client" => web, "a method" => (Action<string>)BackupService.OpenInExplorer,
            _ => RuntimeHelpers.GetUninitializedObject(typeof(BackupService).Assembly.GetType($"WayPoint.App.{seen}")!),
        };
        Assert.Contains(seen, new Held(new { Deep = new List<object> { new { Tool = tool } } }).Strangers);
    }

    [Fact]
    public void A_path_into_the_real_folder_is_seen_wherever_it_is_held()
    {
        var path = Path.Combine(Installed, "example.db");
        Assert.Equal([path], new Held(new { Deep = new List<object> { new { File = path } } }).Places);
        Assert.Equal([path], new Held(new { Deep = new Func<string>(() => path) }).Places);
        Assert.Equal([path], new Held(new { Deep = new FileInfo(path) }).Places);
    }

    [Fact]
    public void A_file_that_is_written_over_is_another_one()
    {
        using var folder = new TempFolder();
        var file = Path.Combine(folder.Path, "example.txt");
        File.WriteAllText(file, "one");
        var before = Listed(new(folder.Path));
        File.WriteAllText(file, "other");
        Assert.NotEqual(before, Listed(new(folder.Path)));
    }

    private static string Listed(DirectoryInfo folder) =>
        folder.Exists ? string.Join('\n', folder.EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Select(f => $"{f.FullName} {(f as FileInfo)?.Length} {f.LastWriteTimeUtc:O}").Order(StringComparer.Ordinal)) : "not there";

    /// <summary>All that a core holds, however deep: what could reach out of it, and every place on the disk.</summary>
    private sealed class Held
    {
        /// <summary>The program's own that reach nothing: they pass on what another one does, hold what they were told, or have all they reach by from outside.</summary>
        private static readonly HashSet<Type> Harmless =
        [
            typeof(OutsidePages), typeof(OutsideHandler), typeof(FixedApps), typeof(FixedProgramDetector), typeof(ScriptedClient), typeof(SessionWorker), typeof(AppsService), typeof(BackupService),
        ];

        /// <summary>What a class outside the app's own assembly reaches the PC, a site or the sim by.</summary>
        private static readonly Type[] Hands =
        [
            typeof(IPageWindowHost), typeof(ITrackerWindow), typeof(IClientLink), typeof(ISimSource), typeof(ISimLink), typeof(ILoopback), typeof(IProgramDetector), typeof(IProgramWatch), typeof(IUrlOpener), typeof(HttpMessageHandler),
            typeof(IToolStarter), typeof(IToolCloser), typeof(IAppFront), typeof(IAppPicker), typeof(IAppStarter), typeof(IAppWatch), typeof(IAppCloser), typeof(IToastSender), typeof(ICardSender), typeof(IUpdateSource),
        ];

        private static readonly Assembly App = typeof(BackupService).Assembly;
        private readonly SortedSet<string> _strangers = new(StringComparer.Ordinal), _places = new(StringComparer.OrdinalIgnoreCase);

        public IEnumerable<string> Strangers => _strangers;
        public IEnumerable<string> Places => _places;

        /// <param name="besides">Held by the test alone.</param>
        public Held(object core, object? besides = null)
        {
            HashSet<object> seen = new(ReferenceEqualityComparer.Instance);
            if (besides is not null) seen.Add(besides);
            Queue<object?> next = new([core]);
            while (next.TryDequeue(out var of))
            {
                if (of is string text)
                {
                    if (text.Contains(@":\", StringComparison.Ordinal)) _places.Add(text);
                    continue;
                }
                if (of is null or Type or MemberInfo || of.GetType() is var type && (type.IsPrimitive || type.IsEnum) || !seen.Add(of)) continue;
                type = of.GetType();
                if (of is Delegate act)
                {
                    foreach (var one in act.GetInvocationList())
                    {
                        next.Enqueue(one.Target);
                        // It has no object that could be looked at.
                        if (one is { Target: null, Method.DeclaringType: { } its } && its.Assembly == App) _strangers.Add($"{its.Name}.{one.Method.Name}");
                    }
                    continue;
                }
                if (of is FileSystemInfo file) next.Enqueue(file.FullName);
                if (of is DbConnection store) next.Enqueue(store.ConnectionString);
                if (of is IEnumerable many and (Array or IList or IDictionary)) foreach (var one in many) next.Enqueue(one is DictionaryEntry e ? e.Value : one);
                if (Reaches(type) && !Harmless.Contains(type) && type.DeclaringType != typeof(SessionWorker)) _strangers.Add(type.Name);
                if (type.Assembly.GetName().Name?.StartsWith("WayPoint", StringComparison.Ordinal) != true && !type.IsGenericType && of is not HttpMessageInvoker) continue;
                for (var t = type; t is not null; t = t.BaseType)
                    foreach (var field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        if (!field.FieldType.IsPointer && !field.FieldType.IsByRefLike) next.Enqueue(field.GetValue(of));
            }
        }

        /// <summary>In the app's assembly every class that stands behind an interface of the program is taken for one, so a new one is seen before anybody names it here.</summary>
        private static bool Reaches(Type type) => type.Assembly != typeof(NothingRealTests).Assembly
            && (Hands.Any(h => h.IsAssignableFrom(type)) || type.Assembly == App && type.GetInterfaces().Any(i => i.Assembly.GetName().Name!.StartsWith("WayPoint", StringComparison.Ordinal)));
    }

    /// <summary>What this test's own work asks the network for. Other tests run beside it.</summary>
    private sealed class Wire : EventListener
    {
        private static readonly AsyncLocal<Wire?> Mine = new();
        private readonly ConcurrentQueue<string> _asked = new();

        public Wire() => Mine.Value = this;
        public IEnumerable<string> Asked => _asked;
        public Action? Heard { get; set; }

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name is "System.Net.Sockets" or "System.Net.NameResolution") EnableEvents(source, EventLevel.Verbose);
        }

        protected override void OnEventWritten(EventWrittenEventArgs told)
        {
            if (Mine.Value != this || told.EventName is not ("ConnectStart" or "ResolutionStart") || told.Payload?[0] is not string to) return;
            _asked.Enqueue(told.EventName == "ResolutionStart" ? to : Address(to));
            Heard?.Invoke();
        }

        /// <summary>"InterNetworkV6:28:{…}" holds the bytes of the address after its family: the port, and then the place.</summary>
        private static string Address(string told)
        {
            var bytes = told[(told.IndexOf('{') + 1)..^1].Split(',').Select(b => byte.Parse(b, CultureInfo.InvariantCulture)).ToArray();
            var place = told.StartsWith("InterNetworkV6", StringComparison.Ordinal) ? new IPAddress(bytes[6..22]) : new IPAddress(bytes[2..6]);
            return $"{(place.IsIPv4MappedToIPv6 ? place.MapToIPv4() : place)}:{(bytes[0] << 8) | bytes[1]}";
        }
    }
}
