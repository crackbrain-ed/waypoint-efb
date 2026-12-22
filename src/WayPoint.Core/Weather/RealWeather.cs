using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Weather;

/// <summary>What was read of the real world's weather to come. A null part could not be read.</summary>
/// <param name="Warnings">All that were read, wherever they are.</param>
/// <param name="AllWarnings">Every warning there is was read: only then "no warnings" may be said.</param>
public sealed record RealWeatherRead(IReadOnlyList<Forecast>? Forecasts, IReadOnlyList<AreaWarning>? Warnings, bool AllWarnings, DateTimeOffset At)
{
    private const int MostCodes = 6;

    /// <summary>Four letters or digits: nothing else can become part of an address.</summary>
    public static bool Code(string? icao) => icao is { Length: 4 } && icao.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9');

    /// <summary>What the forecast's plugin answered: only airports that were asked for, and codes wayPoint knows. Without an answer nothing was read.</summary>
    public static RealWeatherRead Of(Answer<WeatherToCome> said, IReadOnlyCollection<string> asked, DateTimeOffset at) => !said.Is(out var told) ? new(null, null, false, at)
        : new(told.Forecasts?.Where(f => asked.Contains(f.Airport)).Select(f => new Forecast(f.Airport, f.IssuedAt, [.. f.Spells.Select(Part)])).ToList(),
            told.Warnings?.Select(w => new AreaWarning(w.Kind == WarningKind.Storms ? "storms" : "turbulence", w.FromFt, w.ToFt, w.From, w.To, [.. w.Area.Select(c => (c.Lat, c.Lon))])).ToList(),
            told is { AllWarnings: true, Warnings: not null }, at);

    private static ForecastPart Part(ForecastSpell spell) =>
        new(spell.Kind switch { ForecastKind.Main => "main", ForecastKind.AtTimes => "atTimes", _ => "possible" }, spell.From, spell.To,
            [.. spell.Weather.Where(WeatherCodes.Known).Distinct().Take(MostCodes)], spell.GustKt) { Settled = spell.Settled };
}
