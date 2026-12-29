using System.Globalization;

namespace WayPoint.Core.Plans;

/// <summary>A weight is held and compared in kilograms. Only here it becomes words, in the unit its flight's plan was made in.</summary>
public static class Weight
{
    public const double KgPerPound = 0.45359237;

    public static string Text(double kg, bool inPounds) =>
        $"{Math.Round(inPounds ? kg / KgPerPound : kg, MidpointRounding.AwayFromZero).ToString("N0", CultureInfo.InvariantCulture)} {(inPounds ? "lb" : "kg")}";
}
