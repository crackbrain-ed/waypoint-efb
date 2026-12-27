using System.Globalization;
using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace WayPoint.Core.Recording;

/// <param name="Flights">Every flight in the file, whatever its state.</param>
public sealed record StoreFacts(int Version, int Flights);

/// <summary>A copy that did not pass its check. It is not kept.</summary>
public sealed class BadCopyException(string message, Exception? inner = null) : IOException(message, inner);

/// <summary>
/// The one way a flight file is copied: before a format upgrade, after a flight, and when a backup is put in place. SQLite's
/// own backup function makes a whole copy of a file that is open, which a plain file copy does not.
/// </summary>
public static class StoreCopy
{
    public const string Part = ".part";

    /// <summary>How much is copied before the file is let go of for a moment, so a save never waits for a whole copy.</summary>
    public const int PagesAtOnce = 1024;

    private const int Busy = 5, Locked = 6;
    private static readonly TimeSpan Between = TimeSpan.FromMilliseconds(50);

    public static SqliteConnection OpenReadOnly(string path)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false, DefaultTimeout = 2 }.ToString());
        try { db.Open(); }
        catch { db.Dispose(); throw; }
        return db;
    }

    /// <summary>
    /// Written under another name and checked first, so <paramref name="to"/> only ever stands for a whole copy. Throws when
    /// none could be made; what was written of it is gone then.
    /// </summary>
    /// <param name="stop">Looked at between two pieces: true gives the copy up (<see cref="OperationCanceledException"/>).</param>
    /// <param name="patience">How long to wait for a file another connection writes to.</param>
    /// <param name="withoutRaw">For a copy that is kept: it holds nothing that these rules say must go some day. Null: a copy of everything. A copy without them bears the mark of a clean file.</param>
    /// <param name="replaces">For a kept copy written once more in its own place: it must hold every flight and every row of the old one, but what the rules drop. <paramref name="from"/> is that old one, and is closed.</param>
    public static StoreFacts Make(SqliteConnection from, string to, bool overwrite, int pages = -1, Func<bool>? stop = null, TimeSpan patience = default, RealAnswerRules? withoutRaw = null, bool replaces = false)
    {
        var part = to + Part;
        try
        {
            File.Delete(part);
            var source = Facts(from);
            using (var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = part, Pooling = false }.ToString()))
            {
                target.Open();
                Run(from, target, pages, stop, patience);
                if (withoutRaw is not null)
                {
                    if (NeedsRebuild(target)) DropRaw(target, withoutRaw, stop);
                    // Before the check, so a checked copy is never written to again.
                    Mark(target);
                }
            }
            var copy = Check(part);
            if (copy.Version != source.Version) throw new BadCopyException("The copy is of another version.");
            // Flights may have been saved or cancelled meanwhile: the copy is of one moment in between.
            var after = Facts(from);
            if (copy.Flights < Math.Min(source.Flights, after.Flights) || copy.Flights > Math.Max(source.Flights, after.Flights)) throw new BadCopyException("The copy does not hold every flight.");
            if (replaces)
            {
                using var made = OpenReadOnly(part);
                if (!Kept(from).SequenceEqual(Kept(made))) throw new BadCopyException("The copy does not hold everything of the old one.");
                if (withoutRaw is not null && !IsClean(made, withoutRaw)) throw new BadCopyException("The copy is not clean.");
                if (stop?.Invoke() == true) throw new OperationCanceledException();
                // Windows replaces no file that is open.
                from.Close();
            }
            File.Move(part, to, overwrite);
            return copy;
        }
        catch
        {
            foreach (var left in new[] { part, part + "-journal" })
                try { File.Delete(left); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    private static void Run(SqliteConnection from, SqliteConnection to, int pages, Func<bool>? stop, TimeSpan patience)
    {
        using var backup = raw.sqlite3_backup_init(to.Handle, "main", from.Handle, "main");
        if (backup.IsInvalid) throw new SqliteException(raw.sqlite3_errmsg(to.Handle).utf8_to_string(), raw.sqlite3_errcode(to.Handle));
        var waited = TimeSpan.Zero;
        while (true)
        {
            if (stop?.Invoke() == true) throw new OperationCanceledException();
            var said = raw.sqlite3_backup_step(backup, pages);
            if (said == raw.SQLITE_DONE) return;
            if (said == raw.SQLITE_OK)
            {
                waited = TimeSpan.Zero;
                // The file is free now: whoever waits to write goes first.
                Thread.Sleep(1);
                continue;
            }
            if ((said & 0xff) is not (Busy or Locked) || waited >= patience) throw new SqliteException(raw.sqlite3_errstr(said).utf8_to_string(), said & 0xff, said);
            Thread.Sleep(Between);
            waited += Between;
        }
    }

    /// <summary>
    /// The real-world rows and what a twin holds of its source's answer, whatever their age: the rule of <see cref="RealAnswers"/>.
    /// </summary>
    private static void DropRaw(SqliteConnection copy, RealAnswerRules rules, Func<bool>? stop)
    {
        // Asked every so many steps of SQLite's, on this thread: true ends what runs, as sqlite3_interrupt would.
        raw.sqlite3_progress_handler(copy.Handle, 10_000, _ => stop?.Invoke() == true ? 1 : 0, null);
        copy.DefaultTimeout = 0;
        void Do(string sql)
        {
            using var command = copy.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
        // The copy is thrown away if this fails, so it needs no journal, which would hold the rows. VACUUM after it: the
        // rows the flight file itself dropped earlier may still stand in its free space, and came along with the pages.
        try
        {
            Do("PRAGMA journal_mode = OFF; PRAGMA secure_delete = ON;");
            RealAnswers.ClearAll(copy, rules);
            Do("VACUUM;");
        }
        // 9 = interrupted.
        catch (SqliteException e) when (e.SqliteErrorCode == 9) { throw new OperationCanceledException("The copy was given up.", e); }
        finally { raw.sqlite3_progress_handler(copy.Handle, 0, null, null); }
        if (stop?.Invoke() == true) throw new OperationCanceledException();
    }

    /// <summary>The copy is thrown away if this fails, so it needs no journal.</summary>
    private static void Mark(SqliteConnection copy)
    {
        using var command = copy.CreateCommand();
        command.CommandText = "PRAGMA journal_mode = OFF; " + FlightStore.MarkClean;
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// A kept copy bears the mark, and holds nothing these rules drop: a wayPoint from before the rule may have copied a
    /// flight file that a later one had marked.
    /// </summary>
    public static bool IsClean(SqliteConnection copy, RealAnswerRules rules) =>
        Scalar(copy, "PRAGMA application_id") is (long)FlightStore.Clean && !RealAnswers.Any(copy, rules);

    /// <summary>Every flight and every twin by its flight's id, and how many rows each table has that the rules drop none from. A twin that is no JSON says nothing, and is dropped.</summary>
    private static List<string> Kept(SqliteConnection db)
    {
        List<string> All(string sql)
        {
            using var command = db.CreateCommand();
            command.CommandText = sql;
            using var row = command.ExecuteReader();
            List<string> read = [];
            while (row.Read()) read.Add(row.GetString(0));
            return read;
        }
        var tables = All("SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT IN ('real_world', 'real_twins') ORDER BY name");
        // An older format has no twins.
        var twins = All("SELECT name FROM sqlite_master WHERE type = 'table' AND name = 'real_twins'").Count == 0 ? []
            : All("SELECT 'twin ' || flight_id FROM real_twins WHERE json_valid(body) ORDER BY flight_id");
        return [.. All("SELECT id FROM flights ORDER BY id"), .. twins, .. tables.Select(t => $"{t}: {Scalar(db, $"SELECT count(*) FROM \"{t.Replace("\"", "\"\"")}\"")}")];
    }

    /// <summary>
    /// A copy of this file must be rebuilt to hold no real-world answer: some are in it, some were ever asked for, or it has
    /// free pages, where dropped ones may still stand. Every call is counted for longer than a year, so a file that was
    /// asked for none has none in the corners of its used pages either.
    /// </summary>
    public static bool NeedsRebuild(SqliteConnection db) =>
        // An older format has none of these tables.
        Scalar(db, "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name IN ('real_world', 'real_twins', 'real_world_calls')") is 3L
        && (Scalar(db, "PRAGMA freelist_count") is > 0L
            || Scalar(db, "SELECT EXISTS (SELECT 1 FROM real_world) OR EXISTS (SELECT 1 FROM real_twins) OR EXISTS (SELECT 1 FROM real_world_calls)") is 1L);

    /// <summary>Opened to read only: its version, SQLite's own check of it, and how many flights it holds.</summary>
    public static StoreFacts Check(string path)
    {
        try
        {
            using var db = OpenReadOnly(path);
            if (Scalar(db, "PRAGMA quick_check(1)") as string != "ok") throw new BadCopyException("The copy is not whole.");
            return Facts(db);
        }
        catch (SqliteException e) when (e.SqliteErrorCode is not (Busy or Locked)) { throw new BadCopyException(e.Message, e); }
    }

    private static StoreFacts Facts(SqliteConnection db) => new(
        Convert.ToInt32(Scalar(db, "PRAGMA user_version"), CultureInfo.InvariantCulture),
        Convert.ToInt32(Scalar(db, "SELECT count(*) FROM flights"), CultureInfo.InvariantCulture));

    private static object? Scalar(SqliteConnection db, string sql)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}
