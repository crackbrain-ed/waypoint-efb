using Microsoft.Data.Sqlite;
using WayPoint.Core.Booking;
using WayPoint.Core.Lock;
using WayPoint.Core.Recording;
using WayPoint.Core.Setup;
using WayPoint.Plugins;

namespace WayPoint.Tests.Net;

/// <summary>The PC itself, the folder wayPoint's files are in, and what the pilot saved.</summary>
internal sealed class PcStand(World world) : IDisposable
{
    public const string Own = "1.0.0";
    private const string NoFile = "not a file of wayPoint";

    private readonly List<FailsOnce> _stores = [];

    /// <summary>The folder of the first core; a second one brings its own.</summary>
    public TempFolder Folder { get; private set; } = new();
    public SetupSettings Settings { get; private set; } = PinnedRun.Everything with
    {
        MakePlan = true, BookForMe = true, FileForMe = true, ConnectForMe = true, HandleTracker = true, SubmitReport = true,
    };
    public string Scenario { get; private set; } = Scenarios.VamsysVatsim;
    public InMemoryPinStore Pins { get; } = new();
    /// <summary>The version of the page that is open somewhere.</summary>
    public string Page { get; private set; } = Own;

    private string File_(string name) => Path.Combine(Folder.Path, name);

    /// <summary>How long the PC sleeps.</summary>
    public TimeSpan Sleeps { get; set; } = TimeSpan.FromHours(3);

    /// <summary>The first core goes on in another folder.</summary>
    /// <returns>The one before.</returns>
    public TempFolder Moves(TempFolder to)
    {
        var before = Folder;
        Folder = to;
        return before;
    }

    /// <summary>The store of a core, with the fault that is set.</summary>
    public IFlightStore Store(IFlightStore inner)
    {
        var store = new FailsOnce(inner) { Fail = world.Is("store", "fails") };
        _stores.Add(store);
        return store;
    }

    public void Set(string part, string id)
    {
        var on = id != "off";
        switch (part)
        {
            case "makePlan": Settings = Settings with { MakePlan = on, PlanInBrowser = id == "browser" }; break;
            case "auto": Settings = Settings with { BookForMe = on }; break;
            case "file": Settings = Settings with { FileForMe = on }; break;
            case "connect": Settings = Settings with { ConnectForMe = on }; break;
            case "handle": Settings = Settings with { HandleTracker = on, SubmitReport = id == "on" }; break;
            case "startTools": Settings = Settings with { StartTools = on }; break;
            case "closeTools": Settings = Settings with { CloseTools = on }; break;
            case "ids":
                var all = PinnedRun.Everything;
                Settings = Settings with
                {
                    Planner = id == "noPlanner" ? null : all.Planner, PlannerSkipped = id == "noPlanner", Member = id == "noMember" ? null : all.Member, MemberSkipped = id == "noMember",
                    Airline = id == "noAirline" ? null : all.Airline, AirlineSkipped = id == "noAirline",
                };
                break;
            case "scenario":
                Scenario = id switch
                {
                    "airlineOnline" => Scenarios.VamsysVatsim, "airlineOffline" => Scenarios.VamsysOffline, "ownRoute" => Scenarios.SimBriefVatsim,
                    "ownRouteOffline" => Scenarios.SimBriefOffline, _ => Scenarios.JustFly,
                };
                break;
            case "plugin": Settings = Settings with { PluginsOff = id == "off" ? ["forecast"] : null }; break;
            case "pc": if (id != "steady") world.Clock.SetWall(world.Now + (id == "slept" ? Sleeps : TimeSpan.FromHours(-2))); break;
            case "page":
                Page = id == "old" ? "0.9.0" : Own;
                (Pins.State, Pins.Record) = id == "locked" ? (PinFile.Held, Pins.Record) : (PinFile.None, null);
                break;
            case "waypoint": Start(id); break;
            case "store": Spoil(id); break;
            case "flight" when id == "interrupted":
                world.Set("msfs.flight");
                world.Sim.Second();
                world.Set("msfs.closed");
                break;
        }
    }

    private void Start(string id)
    {
        if (id == "fresh")
        {
            Folder.Dispose();
            Folder = new();
        }
        if (id == "updated") Sql(OldBooks.Back(FlightStore.NewestVersion - 1));
    }

    private void Spoil(string id)
    {
        switch (id)
        {
            case "fails": foreach (var store in _stores) store.Fail = true; break;
            case "damaged": File.WriteAllText(Folder.Db, NoFile); break;
            case "settingsDamaged": File.WriteAllText(File_("settings.json"), NoFile); break;
            case "pressesUnread": File.WriteAllText(File_(BookingPressFile.FileName), NoFile); break;
            case "restored":
                var copies = new StoreBackup(Folder.Db, world.Clock);
                if (copies.List().Count == 0) KeepCopy();
                Assert.Equal(RestoreResult.Restored, copies.Restore(copies.List()[0].Name, out _));
                break;
        }
    }

    /// <summary>A copy of the flights as they stand now, which "restored" puts back.</summary>
    public void KeepCopy()
    {
        FlightStore.Open(Folder.Db).Dispose();
        Assert.Equal(BackupResult.Made, new StoreBackup(Folder.Db, world.Clock).Make(() => false));
    }

    /// <summary>What is kept of the plans is no plan any more.</summary>
    public void SpoilPlans() => Sql($"UPDATE plans SET raw_json = '{NoFile}'");

    private void Sql(string sql)
    {
        if (!File.Exists(Folder.Db)) FlightStore.Open(Folder.Db).Dispose();
        using var db = new SqliteConnection($"Data Source={Folder.Db};Pooling=False");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    public void Dispose() => Folder.Dispose();
}
