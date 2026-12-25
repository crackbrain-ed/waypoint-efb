using System.Text.Json;
using System.Text.Json.Serialization;

namespace WayPoint.App;

/// <summary>What is remembered of wayPoint's own window.</summary>
/// <param name="X">With <paramref name="Y"/>, the corner of the normal (restored) window in physical pixels.</param>
/// <param name="Width">With <paramref name="Height"/>, the page's area in 96-dpi units.</param>
/// <param name="ToldTray">The pilot has been told that a close leaves wayPoint running.</param>
/// <param name="Theme">What the page drew last, dark or light, for the splash of the next start. Null: not known.</param>
/// <param name="LessMovement">The pilot has asked the page for less movement.</param>
public sealed record SavedWindow(int X, int Y, double Width, double Height, bool Maximised, bool FullScreen, bool ToldTray,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Theme = null, bool LessMovement = false);

public sealed record ScreenArea(Rectangle Bounds, Rectangle Work, int Dpi, bool Primary);

/// <summary>Where the window goes, in physical pixels.</summary>
public sealed record Placed(Rectangle Window, Size Minimum, bool Maximised, bool FullScreen);

public static class WindowPlace
{
    public const int PageWidth = 1280, PageHeight = 800, MinimumWidth = 1024, MinimumHeight = 768;

    /// <param name="frame">What the bar and the borders add to the page's area at a dpi.</param>
    public static Placed For(SavedWindow? saved, IReadOnlyList<ScreenArea> screens, Func<int, Size> frame)
    {
        var its = Its(saved, screens, frame);
        var screen = its ?? Primary(screens);
        var work = screen.Work;
        var minimum = Capped(Outer(screen, MinimumWidth, MinimumHeight, frame), work);
        var size = Capped(Outer(screen, Math.Max(saved?.Width ?? PageWidth, MinimumWidth),
            Math.Max(saved?.Height ?? PageHeight, MinimumHeight), frame), work);
        var at = its is null
            ? new Point(work.X + (work.Width - size.Width) / 2, work.Y + (work.Height - size.Height) / 2)
            : new Point(Math.Clamp(saved!.X, work.Left, work.Right - size.Width), Math.Clamp(saved.Y, work.Top, work.Bottom - size.Height));
        return new(new(at, size), minimum, its is not null && saved!.Maximised, its is not null && saved!.FullScreen);
    }

    /// <summary>
    /// Where the splash goes: the middle of the work area of the screen the window will open on, at that screen's scale,
    /// never larger than the work area.
    /// </summary>
    public static Rectangle Splash(SavedWindow? saved, IReadOnlyList<ScreenArea> screens, Func<int, Size> frame)
    {
        var screen = Its(saved, screens, frame) ?? Primary(screens);
        var (work, scale) = (screen.Work, screen.Dpi / 96.0);
        var size = Capped(new((int)Math.Round(SplashDrawing.Width * scale), (int)Math.Round(SplashDrawing.Height * scale)), work);
        return new(new(work.X + (work.Width - size.Width) / 2, work.Y + (work.Height - size.Height) / 2), size);
    }

    private static ScreenArea Primary(IReadOnlyList<ScreenArea> screens) => screens.FirstOrDefault(s => s.Primary) ?? screens[0];

    /// <summary>The screen the saved window stands on most; null when it is on none there is.</summary>
    private static ScreenArea? Its(SavedWindow? saved, IReadOnlyList<ScreenArea> screens, Func<int, Size> frame) => saved is null ? null : screens
        .Select(s => (Screen: s, Over: Overlap(s, new(new(saved.X, saved.Y), Outer(s, saved.Width, saved.Height, frame)))))
        .Where(s => s.Over > 0).OrderByDescending(s => s.Over).Select(s => s.Screen).FirstOrDefault();

    /// <summary>
    /// Whether enough of the window's bar is on a screen there is now to take hold of it. Its outer rectangle touching a
    /// screen says nothing: Windows' side borders are invisible and reach over the edge of a snapped or maximised window.
    /// </summary>
    public static bool OnAScreen(Rectangle window, int dpi)
    {
        var bar = new Rectangle(window.X, window.Y, window.Width, 36 * dpi / 96);
        return Screen.AllScreens.Any(s => Rectangle.Intersect(s.WorkingArea, bar) is var seen
            && seen.Width >= 100 * dpi / 96 && seen.Height >= 18 * dpi / 96);
    }

    private static Size Outer(ScreenArea screen, double width, double height, Func<int, Size> frame)
    {
        var (scale, around) = (screen.Dpi / 96.0, frame(screen.Dpi));
        // Capped before the whole number: a huge saved size must not wrap around.
        return new((int)Math.Min(Math.Round(width * scale) + around.Width, 100_000),
            (int)Math.Min(Math.Round(height * scale) + around.Height, 100_000));
    }

    private static Size Capped(Size size, Rectangle work) => new(Math.Min(size.Width, work.Width), Math.Min(size.Height, work.Height));

    private static long Overlap(ScreenArea screen, Rectangle window)
    {
        var both = Rectangle.Intersect(screen.Bounds, window);
        return (long)both.Width * both.Height;
    }
}

/// <summary>How window.json is read and written, made by the build: the splash reads it before anything else is warm.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true)]
[JsonSerializable(typeof(SavedWindow))]
internal sealed partial class SavedWindowJson : JsonSerializerContext;

/// <summary>window.json in the data folder.</summary>
public sealed class WindowFile(string folder, Action<string> log)
{
    private SavedWindow? _held;

    private string File_ => Path.Combine(folder, "window.json");

    /// <summary>Null when missing, unreadable or without a real size: the window then opens as at first.</summary>
    public SavedWindow? Load()
    {
        try
        {
            var read = JsonSerializer.Deserialize(Text(), SavedWindowJson.Default.SavedWindow);
            _held = read is { Width: > 0, Height: > 0 } && double.IsFinite(read.Width) && double.IsFinite(read.Height) ? read : null;
            // Any other word is none. What is held stays as the file has it, so the next save writes it clean.
            return _held is { Theme: not (null or "dark" or "light") } ? _held with { Theme = null } : _held;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    /// <summary>The splash reads it while a reset may delete it: reading stops nobody.</summary>
    private string Text()
    {
        using var reader = new StreamReader(new FileStream(File_, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd();
    }

    /// <summary>Written only when it changed.</summary>
    public void Save(SavedWindow window)
    {
        if (window == _held) return;
        try
        {
            Directory.CreateDirectory(folder);
            var temp = File_ + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(window, SavedWindowJson.Default.SavedWindow));
            File.Move(temp, File_, true);
            _held = window;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"The window's place could not be saved: {e.GetType().Name}");
        }
    }
}
