using System.Reflection;
using Microsoft.Data.Sqlite;
using WayPoint.Core.Recording;

namespace WayPoint.Tests;

/// <summary>
/// The product's own flight file, without the waits for the disk: a flown flight saves some hundred times, and those waits were
/// nearly all its time. What is left out only counts when the PC loses power or the program dies in the middle of a write, so a
/// test about that, about the file itself or about what a next start finds opens <see cref="FlightStore.Open"/> as the program does.
/// </summary>
internal static class QuickStore
{
    public static FlightStore Open(string path)
    {
        var store = FlightStore.Open(path);
        try
        {
            // The first answers with the mode it is in now; a mode that wasn't taken would only show as slow tests.
            if (Ask(store, "PRAGMA journal_mode=MEMORY") is not "memory") throw new InvalidOperationException("The journal did not move to memory.");
            Ask(store, "PRAGMA synchronous=OFF");
            if (Ask(store, "PRAGMA synchronous") is not 0L) throw new InvalidOperationException("The file is still written through to the disk.");
            return store;
        }
        catch
        {
            store.Dispose();
            throw;
        }
    }

    /// <summary>One value asked on the store's own connection: both settings belong to the connection, not to the file.</summary>
    internal static object? Ask(FlightStore store, string sql)
    {
        var field = typeof(FlightStore).GetFields(BindingFlags.NonPublic | BindingFlags.Instance).SingleOrDefault(f => f.FieldType == typeof(SqliteConnection))
            ?? throw new InvalidOperationException("FlightStore no longer holds one SqliteConnection: QuickStore has to find it anew.");
        using var command = ((SqliteConnection)field.GetValue(store)!).CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}

public sealed class QuickStoreTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private static (object?, object?) Settings(FlightStore store) => (QuickStore.Ask(store, "PRAGMA journal_mode"), QuickStore.Ask(store, "PRAGMA synchronous"));

    /// <summary>2 is FULL. The program's own file outlives a power cut, also one a quick test wrote before.</summary>
    [Fact]
    public void The_programs_own_open_writes_through_to_the_disk_with_a_journal_file()
    {
        using (var quick = QuickStore.Open(_folder.Db)) Assert.Equal(("memory", 0L), Settings(quick));
        using var store = FlightStore.Open(_folder.Db);
        Assert.Equal(("delete", 2L), Settings(store));
    }
}
