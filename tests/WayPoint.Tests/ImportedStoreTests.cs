using Microsoft.Data.Sqlite;
using WayPoint.Core.Network;
using WayPoint.Core.Recording;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The imported sessions in the flight file: a table of their own.</summary>
public sealed class ImportedStoreTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private static HistorySession Session(string key, int start = 0, string? from = null, string? to = null) =>
        new(key, "XAMPLE1", At(start), At(start + 3600), from, to);

    private FlightStore Open() => FlightStore.Open(_folder.Db);

    [Fact]
    public void Sessions_are_read_back_oldest_first_with_their_source_and_time()
    {
        using var store = Open();
        Assert.Equal(2, store.SaveImported("real", "VATSIM", [Session("b", 100, "XEXA", "XEXB"), Session("a") with { Callsign = null }], At(500)));

        Assert.Equal(
        [
            new ImportedSession(Session("a") with { Callsign = null }, "VATSIM", At(500)),
            new ImportedSession(Session("b", 100, "XEXA", "XEXB"), "VATSIM", At(500)),
        ], store.LoadImported("real"));
    }

    [Fact]
    public void Only_what_is_new_is_added_and_a_missing_route_is_filled()
    {
        using var store = Open();
        store.SaveImported("real", "VATSIM", [Session("a"), Session("b", 100, "XEXA", "XEXB")], At(500));

        var added = store.SaveImported("real", "VATSIM", [Session("a", 7, "XEXC", "XEXA"), Session("b", 100, "XEXC", "XEXC"), Session("c", 200)], At(900));

        Assert.Equal(1, added);
        var held = store.LoadImported("real");
        Assert.Equal(new ImportedSession(Session("a", 0, "XEXC", "XEXA"), "VATSIM", At(500)), held[0]);
        Assert.Equal(("XEXA", "XEXB"), (held[1].Session.From, held[1].Session.To));
        Assert.Equal(At(900), held[2].ImportedAt);
    }

    /// <summary>A row that 1.0.12 wrote stays as it is and is read as before, beside another network's.</summary>
    [Fact]
    public void Each_networks_sessions_keep_their_own_source()
    {
        Open().Dispose();
        using (var db = new SqliteConnection($"Data Source={_folder.Db};Pooling=False"))
        {
            db.Open();
            using var old = db.CreateCommand();
            old.CommandText = "INSERT INTO imported_sessions VALUES ('real','a','VATSIM',$at,'XAMPLE1',$at,$at + 3600000,NULL,NULL)";
            old.Parameters.AddWithValue("$at", At(0).ToUnixTimeMilliseconds());
            old.ExecuteNonQuery();
        }
        using var store = Open();

        Assert.Equal(1, store.SaveImported("real", "Example Net", [Session("a", 0, "XEXA", "XEXB"), Session("b", 100)], At(900)));

        Assert.Equal([new ImportedSession(Session("a", 0, "XEXA", "XEXB"), "VATSIM", At(0)), new ImportedSession(Session("b", 100), "Example Net", At(900))], store.LoadImported("real"));
    }

    [Fact]
    public void Origins_are_apart()
    {
        using var store = Open();
        store.SaveImported("real", "VATSIM", [Session("a")], At(0));
        Assert.Equal(1, store.SaveImported("replay", "VATSIM", [Session("a")], At(0)));

        Assert.Equal(1, store.RemoveImported("replay"));

        Assert.Empty(store.LoadImported("replay"));
        Assert.Single(store.LoadImported("real"));
        Assert.Equal(0, store.RemoveImported("replay"));
    }

    [Fact]
    public void A_failed_write_stores_none()
    {
        using var store = Open();

        Assert.Throws<StoreException>(() => store.SaveImported("real", "VATSIM", [Session("a"), Session(null!)], At(0)));

        Assert.Empty(store.LoadImported("real"));
    }

    private Dictionary<string, List<string>> Dump()
    {
        using var db = new SqliteConnection($"Data Source={_folder.Db};Pooling=False");
        db.Open();
        List<string> Rows(string sql)
        {
            using var command = db.CreateCommand();
            command.CommandText = sql;
            using var row = command.ExecuteReader();
            List<string> rows = [];
            while (row.Read())
            {
                var values = new object[row.FieldCount];
                row.GetValues(values);
                rows.Add(string.Join('|', values));
            }
            return rows;
        }
        return Rows("SELECT name FROM sqlite_master WHERE type = 'table'").ToDictionary(t => t, t => Rows($"SELECT * FROM {t} ORDER BY rowid"));
    }

    [Fact]
    public void Removing_leaves_every_other_table_as_it_was()
    {
        using var store = Open();
        DebriefSessionTests.Store(store, "f1", 1, source: "replay");
        store.SaveCoaching("goal", [new("goal", "pushback", At(0), null, null, null)]);
        var before = Dump();

        store.SaveImported("replay", "VATSIM", [Session("a")], At(0));
        store.RemoveImported("replay");

        var after = Dump();
        Assert.Equal(before.Keys.Order(), after.Keys.Order());
        foreach (var table in before.Keys) Assert.Equal(before[table], after[table]);
    }

    [Fact]
    public void A_version_7_file_gains_the_table()
    {
        using (var store = Open()) DebriefSessionTests.Store(store, "f1", 1);
        using (var db = new SqliteConnection($"Data Source={_folder.Db};Pooling=False"))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "DROP TABLE approaches; DROP TABLE briefings; DROP TABLE real_world; DROP TABLE real_twins; DROP TABLE real_world_calls; DROP TABLE real_world_holds; DROP TABLE imported_sessions; PRAGMA user_version = 7;";
            command.ExecuteNonQuery();
        }

        using var again = Open();

        Assert.Empty(again.LoadImported("real"));
        Assert.NotNull(again.Load("f1"));
    }
}
