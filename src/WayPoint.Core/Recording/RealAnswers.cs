namespace WayPoint.Core.Recording;

/// <summary>
/// The one rule for Flightradar24's answers, which "should not be stored for more than 30 days from the date it was first
/// received" (integrations.md, "Storage"). The flight file clears them when they are due, and a backup never holds any:
/// nobody opens a backup to clear it later. The outcome, the pilot's own route and wayPoint's comparison stay for good.
/// </summary>
internal static class RealAnswers
{
    public static readonly TimeSpan Kept = TimeSpan.FromDays(30);

    /// <summary>
    /// A date of receipt further ahead of the PC's clock than this was written by a clock that was wrong: the real age
    /// can't be told, so the answer goes now.
    /// </summary>
    public static readonly TimeSpan ClockSlack = TimeSpan.FromMinutes(5);

    /// <summary>A body that is no JSON says neither whose answer it is nor how old. It must go before the others are read.</summary>
    public const string DropBrokenTwins = "DELETE FROM real_twins WHERE NOT json_valid(body)";

    public const string ClearTwins = $"UPDATE real_twins SET body = {Without}body{Fields} WHERE json_extract(body, '$.Source') = 'fr24'";

    /// <summary>What is left to clear in a twin.</summary>
    private const string Holds = "coalesce(json_extract(body, '$.Number'), json_extract(body, '$.Type'), json_extract(body, '$.Day')) IS NOT NULL";

    // Number, type and day are Flightradar24's answer; everything else in a twin is wayPoint's own.
    private const string Without = "json_set(", Fields = ", '$.Number', NULL, '$.Type', NULL, '$.Day', NULL)";

    /// <summary>
    /// The flights whose first answer is due: by the summary the search gave, or by the twin's own time. A time that can't
    /// be read counts as due. $due and $ahead are UTC milliseconds.
    /// </summary>
    private const string DueFlights = """
        SELECT flight_id FROM real_world WHERE provider = 'fr24' AND kind = 'light' AND (received_at <= $due OR received_at > $ahead)
        UNION SELECT flight_id FROM real_twins WHERE json_extract(body, '$.Source') = 'fr24'
            AND coalesce(unixepoch(json_extract(body, '$.LookedAt')) * 1000 <= $due OR unixepoch(json_extract(body, '$.LookedAt')) * 1000 > $ahead, 1)
        """;

    public const string ClearDueTwins = $"{ClearTwins} AND {Holds} AND flight_id IN ({DueFlights})";

    /// <summary>With the first answer go the later ones of the flight: the full summary says the number and type again.</summary>
    public const string DropDueRows = $"""
        DELETE FROM real_world WHERE received_at <= $due OR received_at > $ahead OR (provider = 'fr24' AND flight_id IN ({DueFlights}))
        """;

    /// <summary>A twin saved again from before it was cleared does not bring the answer back: a found one always had a day.</summary>
    public const string SaveTwin = $"""
        INSERT INTO real_twins VALUES ($f, $b) ON CONFLICT(flight_id) DO UPDATE SET body = CASE
            WHEN NOT json_valid(body) THEN $b
            WHEN json_extract(body, '$.Source') = 'fr24' AND json_extract(body, '$.Outcome') = 'found' AND json_extract(body, '$.Day') IS NULL
                AND json_extract(body, '$.LookedAt') = json_extract($b, '$.LookedAt') THEN {Without}$b{Fields}
            ELSE $b END
        """;
}
