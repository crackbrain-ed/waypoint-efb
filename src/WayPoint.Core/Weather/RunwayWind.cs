using System.Globalization;

namespace WayPoint.Core.Weather;

/// <summary>A reported wind split on a runway, in whole knots. The one sum of it: the brief and the page say the same.</summary>
/// <param name="AlongKt">Below 0 it is a tailwind.</param>
/// <param name="AcrossGustKt">Null without gusts.</param>
/// <param name="Side">left or right: where it comes from; null when nothing comes across.</param>
public sealed record RunwayWind(int AlongKt, int AcrossKt, int? AcrossGustKt, string? Side)
{
    /// <summary>Null for a calm or variable wind, and without a runway.</summary>
    public static RunwayWind? Of(WeatherReport report, string? runway) => Of(report.WindFromDeg, report.WindKt, report.GustKt, runway);

    public static RunwayWind? Of(int? fromDeg, int? windKt, int? gustKt, string? runway)
    {
        if (fromDeg is not { } from || windKt is not { } kt || kt <= 0 || Degrees(runway) is not { } heading) return null;
        var angle = (from - heading) * Math.PI / 180;
        var across = Math.Sin(angle);
        var cross = Whole(kt * across);
        int? gust = gustKt is { } g ? Math.Abs(Whole(g * across)) : null;
        return new(Whole(kt * Math.Cos(angle)), Math.Abs(cross), gust, cross == 0 && gust is null or 0 ? null : across < 0 ? "left" : "right");
    }

    /// <summary>A runway's direction from its number, near magnetic as a reported wind is.</summary>
    private static double? Degrees(string? runway) =>
        runway?.Length is 2 or 3 && int.TryParse(runway.AsSpan(0, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 36 ? n * 10 : null;

    private static int Whole(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
