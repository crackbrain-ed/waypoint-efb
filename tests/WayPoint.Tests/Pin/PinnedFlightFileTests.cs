using WayPoint.Core.Plugins;
using System.Text;
using System.Text.Json.Nodes;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Apps;
using WayPoint.Core.Booking;
using WayPoint.Core.Outside;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Recording;
using WayPoint.Core.Reset;
using WayPoint.Core.Setup;
using WayPoint.Core.Stages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>K1.5: what of the real-flight answers is kept and cleared, and what a logbook backup holds. Invented flights, a clock of its own.</summary>
public sealed class PinnedFlightFileTests
{
    private const string Marker = "MARKERthatIsInNoBackup";
    private static readonly string[] Kinds = ["light", "full", "track", "adsblol-route", "adsblol-live", "adsblol-trace"];
    private static readonly string[] Flights = ["fr24-29-days", "fr24-31-days", "adsblol-29-days", "adsblol-31-days"];

    /// <summary>One flight per source and age, each with its twin and a raw row of every kind the source has.</summary>
    private static void Fill(IFlightStore store, DateTimeOffset now)
    {
        foreach (var id in Flights)
        {
            var source = id[..id.IndexOf('-')];
            var received = now.AddDays(id.Contains("29") ? -29 : -31);
            store.Save(new(new StoredFlight { Id = id, Source = "real", StartedAt = At(0), EndedAt = At(3), Status = FlightStatus.Completed },
                Enumerable.Range(0, 3).Select(s => new TrackRow(s, At(s), false, 0, Ground())).ToList(),
                [new StageRow(0, FlightStage.OnStand, At(0), StageBasis.Observed, At(0), 0)], []));
            store.SaveTwin(id, new(received, source, source == "fr24" ? "found" : "route", null, "WPT101", "XTWN", new(2026, 1, 9), "XEXA-XEXB",
                true, true, true, 1, new([new("airTime", "In the air: yours 92 min, the real flight 88 min.")], At(9)), new(2026, 1, 10)));
            foreach (var kind in Kinds.Where(k => k.StartsWith("adsblol") == (source == "adsblol")))
                store.SaveReal(id, source, kind, """{"Flight":"WPT101"}""", source == "adsblol" ? RealSources.Credit : null, received);
        }
    }

    private static JsonNode Holds(IFlightStore store) => new JsonObject(Flights.Select(id => KeyValuePair.Create(id, store.Load(id) is null ? null : (JsonNode?)new JsonObject
    {
        ["track"] = store.LoadTrack(id).Count,
        ["rows"] = PinnedFile.Of(Kinds.Where(k => store.LoadReal(id, k) is not null)),
        ["twin"] = System.Text.Json.JsonSerializer.SerializeToNode(store.LoadTwin(id)),
    })));

    [Fact]
    public void What_clearing_leaves_and_what_a_backup_holds()
    {
        using var folder = new TempFolder();
        var clock = new ManualClock();
        clock.Advance(TimeSpan.FromDays(400));
        // Everything else in the data folder carries the marker.
        var app = new PilotApp("own", "Example Tool", $@"C:\ExampleApps\{Marker}.exe", Marker, true, AppMoment.BeforeSim, true, $"--key {Marker}", $"example/{Marker}");
        Assert.True(new JsonSettingsStore(folder.Path, _ => { }).Save(PinnedRun.Everything with { Apps = [app], Planner = PlannerId.Parse(Marker) }));
        Assert.True(RealSources.Slot(folder.Path, new FakeProtector(), _ => { }).Save(SecretKey.Parse(Marker + Marker)!));
        var reminders = ReportKeeperFile.For(Support.BuiltIns(), folder.Path, _ => { })!;
        Assert.Empty(reminders.Load());
        Assert.True(reminders.Save([new(Marker, "WPT101", true) { Tracker = "pegasus" }]));
        // The parts of the setup as the reset knows them, a folder with a file in it, and what is kept beside them.
        string[] parts = [.. FolderReset.SettingsParts.Select(p => Path.HasExtension(p) ? p : $"{p}/one/marked"), OutsideCalls.FileName, "vatsim-events.json", "aircraft.json",
            "simbrief-profiles.json", "simbrief-airframes.json", "vamsys-airport.json", JumpseatPressFile.FileName, BookingPressFile.FileName, WayPoint.Core.Updates.AppVersionsFile.FileName, "settings.unreadable.json", "pegasus-report.json",
            "wallpapers/one.jpg", "wallpapers/one.thumb.jpg", "logs/waypoint.log", "logs/waypoint.log.old",
            // The example flights' own folder stands in the data folder itself.
            "replay/settings.json", FolderReset.Marker];
        foreach (var path in parts.Distinct().Select(p => Path.Combine(folder.Path, p)).Where(p => !File.Exists(p)))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, Marker);
        }
        var others = Directory.GetFiles(folder.Path, "*", SearchOption.AllDirectories);
        Assert.Equal(parts.Distinct().Select(p => Path.GetFullPath(Path.Combine(folder.Path, p))).Order(StringComparer.Ordinal), others.Order(StringComparer.Ordinal));

        JsonNode before, backedUp, cleared;
        string read;
        var backup = new StoreBackup(folder.Db, clock, _ => null, rules: RealSources.Rules);
        using (var store = FlightStore.Open(folder.Db, rules: RealSources.Rules))
        {
            Fill(store, clock.GetUtcNow());
            before = Holds(store);

            // Only the flight file is read: every other file is held so that nobody can open it.
            List<FileStream> held = [];
            try
            {
                foreach (var other in others) held.Add(new(other, FileMode.Open, FileAccess.Read, FileShare.None));
                read = backup.Make(() => false) == BackupResult.Made ? "made while every other file of the data folder was shut" : "not made without the other files";
            }
            finally { held.ForEach(h => h.Dispose()); }

            store.PurgeReal(clock.GetUtcNow());
            cleared = Holds(store);
        }
        var copy = Path.Combine(backup.Folder, backup.List().Single().Name);
        var bytes = Encoding.Latin1.GetString(File.ReadAllBytes(copy));
        Assert.All(others, f => Assert.True(f.EndsWith(".dat") || File.ReadAllText(f).Contains(Marker), f));
        Assert.DoesNotContain(Marker, bytes);
        Assert.DoesNotContain(Marker, Encoding.Unicode.GetString(File.ReadAllBytes(copy)));
        using (var store = FlightStore.Open(copy, copyFirst: false)) backedUp = Holds(store);

        PinnedFile.Check("flight-file", new JsonObject
        {
            ["asWritten"] = before, ["afterClearing"] = cleared, ["inABackup"] = backedUp, ["backup"] = read, ["backupName"] = Path.GetFileName(copy),
            ["backupsFolder"] = PinnedFile.Of(Directory.GetFiles(backup.Folder).Select(Path.GetFileName)),
        });
    }
}
