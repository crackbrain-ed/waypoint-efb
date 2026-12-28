using WayPoint.Core.Recording;

namespace WayPoint.Tests;

/// <summary>
/// Takes a flight file of this version back to an older one, with its rows. A task that adds a version adds one line
/// to <see cref="Undo"/>; the tests of every older version follow by themselves.
/// </summary>
internal static class OldBooks
{
    /// <summary>What takes back the step to version 2, to version 3, and so on.</summary>
    private static readonly string[] Undo =
    [
        """
        ALTER TABLE flights DROP COLUMN scenario; ALTER TABLE flights DROP COLUMN from_icao; ALTER TABLE flights DROP COLUMN to_icao;
        ALTER TABLE flights DROP COLUMN start_pressed_at; ALTER TABLE track_samples DROP COLUMN touchdown_velocity_fps;
        ALTER TABLE track_samples DROP COLUMN touchdown_pitch_deg; ALTER TABLE track_samples DROP COLUMN touchdown_bank_deg;
        """,
        "DROP TABLE plans;",
        "DROP TABLE external_records; DROP TABLE checks; DROP TABLE asks;",
        "DROP TABLE cancelled_flights;",
        """
        DROP TABLE metrics;
        ALTER TABLE track_samples DROP COLUMN peak_g; ALTER TABLE track_samples DROP COLUMN flaps_index; ALTER TABLE track_samples DROP COLUMN gear_down;
        ALTER TABLE track_samples DROP COLUMN sim_rate; ALTER TABLE track_samples DROP COLUMN slew; ALTER TABLE track_samples DROP COLUMN nav_cdi;
        ALTER TABLE track_samples DROP COLUMN nav_gsi; ALTER TABLE track_samples DROP COLUMN nav_has_gs;
        """,
        "DROP TABLE coaching;",
        "DROP TABLE imported_sessions;",
        "DROP TABLE real_world; DROP TABLE real_twins; DROP TABLE real_world_calls; DROP TABLE real_world_holds;",
        "DROP TABLE approaches; DROP TABLE briefings;",
        "DROP TABLE gaps; DELETE FROM coaching WHERE kind = 'since';",
        "DROP TABLE service_times;",
        "DROP TABLE atc_spans;",
        "ALTER TABLE track_samples DROP COLUMN touchdown_latitude; ALTER TABLE track_samples DROP COLUMN touchdown_longitude;",
        "ALTER TABLE track_samples DROP COLUMN sim_time; ALTER TABLE track_samples DROP COLUMN altimeter_hpa;",
    ];

    /// <summary>The newest version, as SQLite says it.</summary>
    public static string Newest { get; } = FlightStore.NewestVersion.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The SQL that makes a file of <see cref="FlightStore.NewestVersion"/> one of this version.</summary>
    public static string Back(int version)
    {
        Assert.Equal(FlightStore.NewestVersion - 1, Undo.Length);
        return string.Join('\n', Undo.Skip(version - 1).Reverse()) + $"\nPRAGMA user_version = {version};";
    }
}
