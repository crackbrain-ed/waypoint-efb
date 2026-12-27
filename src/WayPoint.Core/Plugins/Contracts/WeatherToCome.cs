using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>Whether a part of a forecast lasts, comes at times, or only may come.</summary>
public enum ForecastKind { Main, AtTimes, Possible }

/// <summary>A layer of cloud in a forecast.</summary>
/// <param name="Cover">FEW, SCT, BKN or OVC, or VV where the sky can't be seen. CLR, SKC, NSC or CAVOK say that there is none that matters.</param>
/// <param name="BaseFt">Above the airport; with VV how far one sees up. Every layer has one; where there is no cloud it is null.</param>
public sealed record ForecastCloud(string Cover, int? BaseFt);

/// <param name="Weather">The codes of the weather, as in a METAR: "-SHRA", "TS". Text from outside: the core takes the ones it knows.</param>
public sealed record ForecastSpell(ForecastKind Kind, DateTimeOffset From, DateTimeOffset To, ImmutableList<string> Weather, int? GustKt)
{
    /// <summary>A change that comes bit by bit is complete by then; until then what was before may last.</summary>
    public DateTimeOffset? Settled { get; init; }

    /// <summary>Empty where this part says nothing of cloud; null where that can't be read. Then the core tells no cloud from it.</summary>
    public ImmutableList<ForecastCloud>? Clouds { get; init; }
}

public sealed record AirportForecast(string Airport, DateTimeOffset? IssuedAt, ImmutableList<ForecastSpell> Spells)
{
    /// <summary>The forecast's own words, or null when they are not given. Text from outside: the core cuts it and shows it nowhere.</summary>
    public string? Text { get; init; }
}

public sealed record MapPoint(double Lat, double Lon);

public enum WarningKind { Turbulence, Storms }

/// <summary>A warning of severe turbulence or thunderstorms in an area.</summary>
/// <param name="FromFt">Null: from the ground.</param>
/// <param name="ToFt">Null: no upper level is told. Without both the warning doesn't tell its level.</param>
/// <param name="Area">Its corners, three at the least.</param>
public sealed record WarnedArea(WarningKind Kind, double? FromFt, double? ToFt, DateTimeOffset From, DateTimeOffset To, ImmutableList<MapPoint> Area);

/// <summary>What was read of the real world's weather to come. A null part could not be read.</summary>
/// <param name="Forecasts">An airport without a forecast is missing from the list.</param>
/// <param name="AllWarnings">Every warning there is was read: only then "no warnings" may be said.</param>
public sealed record WeatherToCome(ImmutableList<AirportForecast>? Forecasts, ImmutableList<WarnedArea>? Warnings, bool AllWarnings);

/// <summary>Who tells the real world's weather to come. It is read once when the plan is in and once at the top of descent.</summary>
public interface IForecast : IRole
{
    /// <summary>The core allows it the time of this many answers from outside, one after another.</summary>
    const int MostCalls = 3;

    /// <param name="airports">The codes to ask for, four letters or digits each. The route is never told.</param>
    /// <param name="now">Times too far from it are not taken.</param>
    Task<Answer<WeatherToCome>> ReadAsync(ImmutableList<string> airports, DateTimeOffset now, CancellationToken ct);
}
