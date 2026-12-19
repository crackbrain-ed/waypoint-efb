namespace WayPoint.Core.Setup;

/// <summary>The picture behind every screen, and its tint. The tint is text: an unknown word must not set the file aside.</summary>
public sealed record WallpaperSettings(string? Picture = null, int Strength = 45, string Tint = "theme", bool PlainInFlight = false, bool ShowAircraft = true,
    int PanelOpacity = 100, bool ShowTips = true, bool ReduceMotion = false);

public static class Wallpapers
{
    public const int MaxStrength = 90, MaxOwn = 6, MinPanelOpacity = 70, MaxPanelOpacity = 100;

    public static IReadOnlyList<string> Shipped { get; } =
        [
            "dusk-city", "above-the-clouds", "night-approach", "stars-at-cruise", "golden-coast", "chart-lines",
            "winter-dawn", "spring-hills", "summer-coast", "autumn-hills",
        ];

    public static IReadOnlyList<string> Tints { get; } = ["theme", "blue", "green", "amber", "violet"];

    public static bool IsShipped(string id) => Shipped.Contains(id);

    /// <summary>32 lower-case hex digits: the names wayPoint gives the pilot's own pictures.</summary>
    public static bool IsOwnId(string id) => id is { Length: 32 } && id.All(char.IsAsciiHexDigitLower);

    public static WallpaperSettings Clean(WallpaperSettings? read)
    {
        if (read is null) return new();
        return read with
        {
            Picture = read.Picture is { } picture && (IsShipped(picture) || IsOwnId(picture)) ? picture : null,
            Strength = Math.Clamp(read.Strength, 0, MaxStrength),
            PanelOpacity = Math.Clamp(read.PanelOpacity, MinPanelOpacity, MaxPanelOpacity),
            Tint = read.Tint is { } tint && Tints.Contains(tint) ? tint : "theme",
        };
    }
}
