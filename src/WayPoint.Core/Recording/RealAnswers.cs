using Microsoft.Data.Sqlite;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Recording;

/// <summary>
/// How long the answers of each source of real flights are kept, by the source's key, as its plugin declares it. It is handed
/// to the flight file and to the backups straight from the list wayPoint was built with, and not from the plugins that run: one that
/// was refused or has failed changes nothing of what must go.
/// </summary>
public sealed class RealAnswerRules
{
    /// <summary>For a source nobody declares any more, or not in order: nothing of it is kept for longer than any source allows.</summary>
    private static readonly AnswersKept Strictest = new(30) { Cleared = [.. RealAnswers.Fields] };

    private readonly Dictionary<string, AnswersKept> _of = new(StringComparer.Ordinal);

    public RealAnswerRules(IEnumerable<PluginManifest> sources)
    {
        foreach (var source in sources)
            if (source.Keeps is { } keeps && ManifestCheck.IsKept(keeps)) _of.TryAdd(source.Id, keeps);
    }

    /// <summary>Every source by the strictest rule.</summary>
    public static RealAnswerRules None { get; } = new([]);

    public AnswersKept For(string source) => _of.GetValueOrDefault(source, Strictest);
}

/// <summary>
/// The one way the answers of a source leave the flight file: when they are due by its <see cref="AnswersKept"/>. A backup never
/// holds any: nobody opens a backup to clear it later. The outcome, the pilot's own route and wayPoint's comparison stay for
/// good. Every statement is fixed: a source's key and which fields go are values bound to it.
/// </summary>
internal static class RealAnswers
{
    /// <summary>The fields of a twin a source can declare as its answer. Everything else in a twin is wayPoint's own.</summary>
    public const string Number = "number", Type = "type", Day = "day";
    public static IReadOnlyList<string> Fields { get; } = [Number, Type, Day];

    /// <summary>
    /// A date of receipt further ahead of the PC's clock than this was written by a clock that was wrong: the real age
    /// can't be told, so the answer goes now.
    /// </summary>
    public static readonly TimeSpan ClockSlack = TimeSpan.FromMinutes(5);

    /// <summary>A body that is no JSON says neither whose answer it is nor how old. It must go before the others are read.</summary>
    public const string DropBrokenTwins = "DELETE FROM real_twins WHERE NOT json_valid(body)";

    /// <summary>Whose answer a twin is. NULL for one that doesn't say: it is no source's, and nothing of it is cleared.</summary>
    private const string SourceOf = "CAST(json_extract(body, '$.Source') AS TEXT)";

    private const string Sources = $"SELECT provider FROM real_world UNION SELECT {SourceOf} FROM real_twins WHERE {SourceOf} IS NOT NULL";

    /// <param name="body">The column or the parameter that holds the twin.</param>
    private static string Without(string body) => $"""
        json_set({body}, '$.Number', CASE WHEN $number THEN NULL ELSE json_extract({body}, '$.Number') END,
            '$.Type', CASE WHEN $type THEN NULL ELSE json_extract({body}, '$.Type') END, '$.Day', CASE WHEN $day THEN NULL ELSE json_extract({body}, '$.Day') END)
        """;

    private static readonly string ClearTwins = $"UPDATE real_twins SET body = {Without("body")} WHERE {SourceOf} = $source AND {Holds}";

    /// <summary>What is left to clear in a twin.</summary>
    private const string Holds = "($number AND json_extract(body, '$.Number') IS NOT NULL OR $type AND json_extract(body, '$.Type') IS NOT NULL OR $day AND json_extract(body, '$.Day') IS NOT NULL)";

    /// <summary>
    /// The source's flights whose first answer is due: by the summary the search gave, or by the twin's own time. A time that
    /// can't be read counts as due. $due and $ahead are UTC milliseconds.
    /// </summary>
    private const string DueFlights = $"""
        SELECT flight_id FROM real_world WHERE provider = $source AND kind = 'light' AND (received_at <= $due OR received_at > $ahead)
        UNION SELECT flight_id FROM real_twins WHERE {SourceOf} = $source
            AND coalesce(unixepoch(json_extract(body, '$.LookedAt')) * 1000 <= $due OR unixepoch(json_extract(body, '$.LookedAt')) * 1000 > $ahead, 1)
        """;

    private static readonly string ClearDueTwins = $"{ClearTwins} AND flight_id IN ({DueFlights})";

    /// <summary>With the first answer go the later ones of the flight, where they say again what was cleared: the full summary has the number and type.</summary>
    private const string DropDueRows = $"""
        DELETE FROM real_world WHERE provider = $source AND (received_at <= $due OR received_at > $ahead OR ($day AND flight_id IN ({DueFlights})))
        """;

    /// <summary>A twin saved again from before it was cleared does not bring the answer back: a found one always had a day.</summary>
    private static readonly string SaveTwin = $"""
        INSERT INTO real_twins VALUES ($f, $b) ON CONFLICT(flight_id) DO UPDATE SET body = CASE
            WHEN NOT json_valid(body) THEN $b
            WHEN $day AND {SourceOf} = $source AND json_extract(body, '$.Outcome') = 'found' AND json_extract(body, '$.Day') IS NULL
                AND json_extract(body, '$.LookedAt') = json_extract($b, '$.LookedAt') THEN {Without("$b")}
            ELSE $b END
        """;

    private static int Run(SqliteConnection db, SqliteTransaction? tx, string sql, string? source, AnswersKept? rule, params (string Name, object Value)[] more)
    {
        using var command = db.CreateCommand();
        (command.CommandText, command.Transaction) = (sql, tx);
        if (source is not null) command.Parameters.AddWithValue("$source", source);
        if (rule is not null)
            foreach (var field in Fields) command.Parameters.AddWithValue("$" + field, rule.Cleared.Contains(field));
        foreach (var (name, value) in more) command.Parameters.AddWithValue(name, value);
        return command.ExecuteNonQuery();
    }

    private static List<string> SourcesIn(SqliteConnection db, SqliteTransaction? tx)
    {
        using var command = db.CreateCommand();
        (command.CommandText, command.Transaction) = (Sources, tx);
        using var row = command.ExecuteReader();
        List<string> found = [];
        while (row.Read()) found.Add(row.GetString(0));
        return found;
    }

    /// <summary>What is due now, of every source the file holds something of. Returns how many rows and twins.</summary>
    public static int ClearDue(SqliteConnection db, SqliteTransaction tx, RealAnswerRules rules, DateTimeOffset now)
    {
        var gone = Run(db, tx, DropBrokenTwins, null, null);
        foreach (var source in SourcesIn(db, tx))
        {
            var rule = rules.For(source);
            (string, object)[] times = [("$due", (now - TimeSpan.FromDays(rule.Days)).ToUnixTimeMilliseconds()), ("$ahead", (now + ClockSlack).ToUnixTimeMilliseconds())];
            gone += Run(db, tx, ClearDueTwins, source, rule, times) + Run(db, tx, DropDueRows, source, rule, times);
        }
        return gone;
    }

    /// <summary>For a copy that is kept: every raw row, and what each twin holds of its source's answer, whatever their age.</summary>
    public static void ClearAll(SqliteConnection db, RealAnswerRules rules)
    {
        Run(db, null, "DELETE FROM real_world", null, null);
        Run(db, null, DropBrokenTwins, null, null);
        foreach (var source in SourcesIn(db, null)) Run(db, null, ClearTwins, source, rules.For(source));
    }

    /// <summary>Something <see cref="ClearAll"/> would take is in the file. False for a format without these tables.</summary>
    public static bool Any(SqliteConnection db, RealAnswerRules rules)
    {
        bool Is(string sql, string? source = null, AnswersKept? rule = null)
        {
            using var command = db.CreateCommand();
            command.CommandText = sql;
            if (source is not null) command.Parameters.AddWithValue("$source", source);
            if (rule is not null)
                foreach (var field in Fields) command.Parameters.AddWithValue("$" + field, rule.Cleared.Contains(field));
            return command.ExecuteScalar() is 1L;
        }
        if (!Is("SELECT count(*) = 2 FROM sqlite_master WHERE type = 'table' AND name IN ('real_world', 'real_twins')")) return false;
        return Is("SELECT EXISTS (SELECT 1 FROM real_world) OR EXISTS (SELECT 1 FROM real_twins WHERE NOT json_valid(body))")
            || SourcesIn(db, null).Any(source => Is($"SELECT EXISTS (SELECT 1 FROM real_twins WHERE {SourceOf} = $source AND {Holds})", source, rules.For(source)));
    }

    public static void Save(SqliteConnection db, RealAnswerRules rules, string flightId, string? source, string body) =>
        Run(db, null, SaveTwin, source ?? "", rules.For(source ?? ""), ("$f", flightId), ("$b", body));
}
