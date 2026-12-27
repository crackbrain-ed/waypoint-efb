using System.Collections.Immutable;
using WayPoint.Core.Plugins.Contracts;
using static WayPoint.Core.Plugins.Contracts.WeatherLimits;

namespace WayPoint.Core.Weather;

/// <summary>What was read of the real world's weather to come. A null part could not be read.</summary>
/// <param name="Warnings">All that were read, wherever they are.</param>
/// <param name="AllWarnings">Every warning there is was read: only then "no warnings" may be said.</param>
public sealed record RealWeatherRead(IReadOnlyList<Forecast>? Forecasts, IReadOnlyList<AreaWarning>? Warnings, bool AllWarnings, DateTimeOffset At)
{
    /// <summary>When the forecasts were read: the warnings may be read later than they.</summary>
    public DateTimeOffset ForecastsAt { get; init; } = At;

    /// <summary>Four letters or digits: nothing else can become part of an address.</summary>
    public static bool Code(string? icao) => icao is { Length: 4 } && icao.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9');

    /// <summary>
    /// What the forecast's plugin answered, held to <see cref="WeatherLimits"/>: only airports that were asked for, and codes
    /// wayPoint knows. Without an answer nothing was read, and a list with nothing in a place is not read.
    /// </summary>
    /// <param name="askedAt">The time the plugin was told.</param>
    public static RealWeatherRead Of(Answer<WeatherToCome> said, IReadOnlyCollection<string> asked, DateTimeOffset askedAt, DateTimeOffset at)
    {
        if (!said.Is(out var told)) return new(null, null, false, at);
        var warnings = WarningsOf(told.Warnings, askedAt, out var whole);
        return new(ForecastsOf(told.Forecasts, asked, askedAt), warnings, told.AllWarnings && whole, at);
    }

    private static List<Forecast>? ForecastsOf(ImmutableList<AirportForecast>? told, IReadOnlyCollection<string> asked, DateTimeOffset now)
    {
        if (told is null) return null;
        List<Forecast> read = [];
        foreach (var forecast in told.Take(MostForecasts))
        {
            if (forecast is not { Airport: { } airport, Spells: { } spells }) return null;
            var taken = spells.Take(MostSpells).ToList();
            if (taken.Any(s => s?.Weather is null)) return null;
            if (!asked.Contains(airport) || read.Any(f => f.Icao == airport)) continue;
            var parts = taken.Select(s => Part(s, now)).OfType<ForecastPart>().ToList();
            if (parts.Any(p => p.Kind == "main")) read.Add(new(airport, forecast.IssuedAt is { } issued && Near(issued, now, ForecastNear) ? issued : null, parts) { Text = Recording.ToldText.Cut(forecast.Text) });
        }
        return read;
    }

    private static ForecastPart? Part(ForecastSpell spell, DateTimeOffset now)
    {
        var kind = spell.Kind switch { ForecastKind.Main => "main", ForecastKind.AtTimes => "atTimes", ForecastKind.Possible => "possible", _ => null };
        if (kind is null || !Near(spell.From, now, ForecastNear) || !Near(spell.To, now, ForecastNear) || spell.To <= spell.From || spell.To - spell.From > LongestSpell) return null;
        return new(kind, spell.From, spell.To, [.. spell.Weather.Take(LongestCodes).Where(c => c is not null && WeatherCodes.Known(c)).Distinct().Take(MostCodes)],
            spell.GustKt is { } gust && In(gust, 0, MostGustKt) ? gust : null)
        {
            Settled = spell.Settled is { } settled && settled > spell.From && settled <= spell.To ? settled : null,
            Clouds = Clouds(spell.Clouds),
        };
    }

    /// <summary>Null as soon as one layer can't be read: the lowest could be that one. The rest of the part stands.</summary>
    private static List<CloudLayer>? Clouds(ImmutableList<ForecastCloud>? told)
    {
        if (told is null || told.Count > MostClouds) return null;
        List<CloudLayer> layers = [];
        foreach (var layer in told)
            switch (layer)
            {
                case { Cover: "CLR" or "SKC" or "NSC" or "CAVOK" }: layers.Add(new(CloudCover.None, null, null)); break;
                case { Cover: "FEW" or "SCT" or "BKN" or "OVC" or "VV", BaseFt: { } feet } when In(feet, 0, HighestFt): layers.Add(new(layer.Cover, feet, null)); break;
                default: return null;
            }
        return layers;
    }

    /// <param name="whole">None had to be left out.</param>
    private static List<AreaWarning>? WarningsOf(ImmutableList<WarnedArea>? told, DateTimeOffset now, out bool whole)
    {
        whole = false;
        if (told is null) return null;
        List<AreaWarning> read = [];
        var all = told.Count <= MostLists * MostWarnings * MostAreas;
        foreach (var warning in told.Take(MostLists * MostWarnings * MostAreas))
        {
            if (warning?.Area is not { } area || (area.Count <= MostCorners && area.Contains(null!))) return null;
            var kind = warning.Kind switch { WarningKind.Turbulence => "turbulence", WarningKind.Storms => "storms", _ => null };
            var (low, high) = (Level(warning.FromFt), Level(warning.ToFt));
            if (kind is null || !Near(warning.From, now, WarningNear) || !Near(warning.To, now, WarningNear) || warning.To <= warning.From || low > high
                || area.Count is < FewestCorners or > MostCorners || area.Any(c => !In(c.Lat, -90, 90) || !In(c.Lon, -180, 180))) { all = false; continue; }
            read.Add(new(kind, low, high, warning.From, warning.To, [.. area.Select(c => (c.Lat, c.Lon))]));
        }
        whole = all;
        return read;
    }

    private static double? Level(double? feet) => feet is { } ft && In(ft, 0, HighestFt) ? ft : null;
}
