namespace WayPoint.Core.Plugins.Contracts;

/// <summary>What is taken of an answer about a real flight, and no more: the core holds what a plugin read to it.</summary>
public static class RealLimits
{
    /// <summary>More flights than are asked for at once, and more points than one answer can hold.</summary>
    public const int MostFlights = 100, MostPoints = 500_000;
    public const int LongestId = 64, LongestText = 40, LongestPath = 1000, LongestPost = 4000;
    public const double MostKm = 50_000, MostSeconds = 200_000;
    public const int LowestFt = -2_000, HighestFt = 200_000, MostKt = 5_000, MostCredits = 1_000_000_000;
}
