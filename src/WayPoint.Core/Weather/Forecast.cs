using System.Text.RegularExpressions;

namespace WayPoint.Core.Weather;

/// <param name="Kind">main for what lasts, atTimes for TEMPO, possible for PROB.</param>
/// <param name="Weather">The codes of the weather: "-SHRA", "TS".</param>
public sealed record ForecastPart(string Kind, DateTimeOffset From, DateTimeOffset To, IReadOnlyList<string> Weather, int? GustKt)
{
    /// <summary>A change that comes bit by bit (BECMG) is complete by then; until then what was before may last.</summary>
    public DateTimeOffset? Settled { get; init; }
    /// <summary>Empty where the part says nothing of cloud, null where that could not be read.</summary>
    public IReadOnlyList<CloudLayer>? Clouds { get; init; }
    public bool Storms => Weather.Any(c => c.Contains("TS", StringComparison.Ordinal));
    /// <summary>light, moderate or heavy; null without rain.</summary>
    public string? Rain => WeatherCodes.Rain(Weather);
}

public sealed record Forecast(string Icao, DateTimeOffset? IssuedAt, IReadOnlyList<ForecastPart> Parts)
{
    /// <summary>Its own words as they came, cut at <see cref="Recording.ToldText.Longest"/>; null when they were not given.</summary>
    public string? Text { get; init; }
}

/// <summary>What the forecast says for one moment, in values.</summary>
/// <param name="Storms">expected, atTimes, possible or none.</param>
/// <param name="From">The hours of the part that tells of the storms.</param>
public sealed record ForecastAt(string Storms, DateTimeOffset? From, DateTimeOffset? To, string? Rain, int? GustKt)
{
    /// <summary>How sure the rain and the gusts are: expected, atTimes or possible, as for the storms. Null without them.</summary>
    public string? RainHow { get; init; }
    public string? GustHow { get; init; }
    /// <summary>Of what lasts then; cloud that comes at times or only may come is not in it. FEW, SCT, BKN, OVC, VV or <see cref="Weather.CloudCover.None"/>; null when it isn't told.</summary>
    public string? CloudCover { get; init; }
    /// <summary>The lowest broken or overcast base; null with less.</summary>
    public int? CloudBaseFt { get; init; }
}

public static class CloudCover
{
    /// <summary>The forecast says that no cloud matters.</summary>
    public const string None = "none";
}

public static partial class WeatherCodes
{
    [GeneratedRegex(@"\A[-+]?(?:VC)?(?:MI|BC|PR|DR|BL|SH|TS|FZ|DZ|RA|SN|SG|IC|PL|GR|GS|UP|BR|FG|FU|VA|DU|SA|HZ|PO|SQ|FC|SS|DS){1,5}\z")]
    private static partial Regex Code();

    public static bool Known(string code) => Code().IsMatch(code);

    /// <summary>The strongest rain among the codes.</summary>
    public static string? Rain(IEnumerable<string> codes)
    {
        var falls = codes.Where(c => c.Contains("RA", StringComparison.Ordinal) || c.Contains("DZ", StringComparison.Ordinal)).ToList();
        return falls.Count == 0 ? null : falls.Any(c => c[0] == '+') ? "heavy" : falls.Any(c => c[0] != '-') ? "moderate" : "light";
    }
}

/// <summary>What is made of a forecast.</summary>
public static class ForecastDocument
{
    /// <summary>What it says for a moment, or null where it does not reach.</summary>
    public static ForecastAt? At(Forecast forecast, DateTimeOffset moment)
    {
        var then = forecast.Parts.Where(p => p.From <= moment && moment < p.To).ToList();
        if (then.Where(p => p.Kind == "main").MaxBy(p => p.From) is not { } main) return null;
        // While a change comes in, the part before it counts too, up to the end of the change.
        var before = main.Settled > moment ? forecast.Parts.Where(p => p.Kind == "main" && p.From < main.From).MaxBy(p => p.From) : null;
        List<ForecastPart> told = [main, .. then.Where(p => p.Kind != "main")];
        if (before is not null) told.Add(before with { To = main.Settled!.Value });
        var storm = told.FirstOrDefault(p => p is { Storms: true, Kind: "main" }) ?? told.FirstOrDefault(p => p is { Storms: true, Kind: "atTimes" }) ?? told.FirstOrDefault(p => p.Storms);
        var cloud = CloudAt(forecast, moment);
        // With storms their own part tells of rain and gusts; without, whatever the forecast has for that time.
        var of = storm is null ? told : [storm];
        return new(storm is null ? "none" : storm.Kind == "main" ? "expected" : storm.Kind, storm?.From, storm?.To,
            WeatherCodes.Rain(of.SelectMany(p => p.Weather)), of.Max(p => p.GustKt))
        {
            // Of the strongest rain and gust, the surest part that has it.
            RainHow = How(WeatherCodes.Rain(of.SelectMany(p => p.Weather)) is { } rain ? of.Where(p => p.Rain == rain) : []),
            GustHow = How(of.Max(p => p.GustKt) is { } gust ? of.Where(p => p.GustKt == gust) : []),
            CloudCover = cloud?.Cover, CloudBaseFt = cloud is { Cover: "BKN" or "OVC" or "VV" } ? cloud.BaseFt : null,
        };
    }

    private static string? How(IEnumerable<ForecastPart> parts)
    {
        var kinds = parts.Select(p => p.Kind).ToList();
        return kinds.Count == 0 ? null : kinds.Contains("main") ? "expected" : kinds.Contains("atTimes") ? "atTimes" : "possible";
    }

    /// <summary>The layer that counts at a moment: the lowest that covers most of the sky, else the one that covers more.</summary>
    private static CloudLayer? CloudAt(Forecast forecast, DateTimeOffset moment)
    {
        var next = moment;
        foreach (var part in forecast.Parts.Where(p => p.Kind == "main" && p.From <= moment).OrderByDescending(p => p.From))
        {
            // Between the two the forecast says nothing.
            if (part.To < next) return null;
            next = part.From;
            // A change that still comes in is not there yet, and one that names no cloud leaves it as it was.
            if (part.Settled > moment || part is { Settled: not null, Clouds.Count: 0 }) continue;
            return part.Clouds?.Where(c => c.Cover is "BKN" or "OVC" or "VV").MinBy(c => c.BaseFt)
                ?? part.Clouds?.OrderByDescending(c => c.Cover == "SCT" ? 2 : c.Cover == "FEW" ? 1 : 0).ThenBy(c => c.BaseFt).FirstOrDefault();
        }
        return null;
    }
}
