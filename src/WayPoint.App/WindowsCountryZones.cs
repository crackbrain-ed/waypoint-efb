using System.Runtime.InteropServices;
using WayPoint.Core.Airports;

namespace WayPoint.App;

/// <summary>Windows' own list of the zones of a country (icu.dll, part of Windows 10 and 11). Nothing is asked outside this PC.</summary>
public sealed class WindowsCountryZones(Action<string>? log = null) : ICountryZones
{
    /// <summary>Each zone once, and only those of a place: no "Etc/GMT+2".</summary>
    private const int OfPlaces = 2;
    private const int MostZones = 100;
    /// <summary>In the list, but not known to .NET on Windows: the zone whose clocks it has shared since November 2022.</summary>
    private static readonly Dictionary<string, string> Same = new(StringComparer.Ordinal) { ["America/Ciudad_Juarez"] = "America/Denver" };
    private int _told;

    public IReadOnlyList<TimeZoneInfo> Of(string country)
    {
        if (country is not { Length: 2 } || !country.All(char.IsAsciiLetterUpper)) return [];
        return Safely(() => Read(country), () =>
        {
            if (Interlocked.Exchange(ref _told, 1) == 0) log?.Invoke("Windows gives no time zones of a country: no local time is shown.");
        });
    }

    /// <summary>A Windows without icu.dll, or with another one, gives none.</summary>
    internal static IReadOnlyList<TimeZoneInfo> Safely(Func<IReadOnlyList<TimeZoneInfo>> read, Action? missing)
    {
        try { return read(); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            missing?.Invoke();
            return [];
        }
    }

    private static IReadOnlyList<TimeZoneInfo> Read(string country)
    {
        var failed = 0;
        var list = ucal_openTimeZoneIDEnumeration(OfPlaces, country, 0, ref failed);
        if (list == 0) return [];
        try
        {
            List<TimeZoneInfo> zones = [];
            while (failed <= 0 && uenum_next(list, out _, ref failed) is var name && name != 0)
            {
                // One that .NET doesn't know could be the one that disagrees.
                if (zones.Count == MostZones || Marshal.PtrToStringAnsi(name) is not { } id 
                    || !TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) && !(Same.TryGetValue(id, out var same) && TimeZoneInfo.TryFindSystemTimeZoneById(same, out zone))) return [];
                zones.Add(zone);
            }
            return failed > 0 ? [] : zones;
        }
        finally { uenum_close(list); }
    }

    // Above 0 the last value is an error; below it, a warning.
    [DllImport("icu.dll", CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint ucal_openTimeZoneIDEnumeration(int kind, string region, nint rawOffset, ref int status);

    [DllImport("icu.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint uenum_next(nint list, out int length, ref int status);

    [DllImport("icu.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void uenum_close(nint list);
}
