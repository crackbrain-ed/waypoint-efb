using System.Collections.Concurrent;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace WayPoint.App;

/// <summary>
/// The start picture as the program draws it: the one of the page (src/web/index.html and public/start.css) with the same
/// points, words, order and times. SplashDrawingTests holds the two together. It knows no window and no clock.
/// </summary>
internal static class SplashDrawing
{
    /// <summary>The splash at 96 dpi.</summary>
    public const int Width = 608, Height = 246;
    /// <summary>The page's box and how large it stands in the splash.</summary>
    public const int BoxWidth = 800, BoxHeight = 260;
    public const float BoxScale = 0.7f;

    public const float WordSize = 27, NameSize = 40, MarkSize = 72, MarkGround = 46, Half = 11;
    /// <summary>When the last part has come to rest.</summary>
    public const int End = 1280;

    public const int LineFrom = 140, LineTakes = 900, ComeTakes = 260, BlinkTakes = 420;
    public const int MarkFrom = 880, MarkTakes = 340, NameFrom = 1020, NameTakes = 260;
    /// <summary>The part of a blink that is its rise, and how large the point is at its height.</summary>
    public const double BlinkRise = 0.194, BlinkScale = 1.45, PointFrom = 0.3, MarkSmall = 0.4;

    /// <param name="At">The point's middle.</param>
    /// <param name="Come">When the point and its word come.</param>
    /// <param name="Blink">When it blinks: the line is there.</param>
    public sealed record Stop(string Word, PointF At, float Baseline, int Come, int Blink);

    public static IReadOnlyList<Stop> Stops { get; } =
    [
        new("Dispatch", new(60, 78), 54, 60, 140),
        new("Orchestrate", new(220, 176), 220, 250, 372),
        new("Operate", new(380, 78), 54, 440, 604),
        new("Insights", new(540, 176), 220, 630, 836),
    ];

    public const string Name = "wayPoint";
    public static PointF Mark { get; } = new(700, 130);
    public const float NameBaseline = 220;

    /// <param name="Edge">The line of 1 px around it; null when Windows draws it.</param>
    public sealed record Colours(Color Ground, Color Line, Color Point, Color Word, Color? Edge);

    public static Colours Dark { get; } = new(BarColours.Dark.Back, Rgb(0x8CCBFF), Rgb(0xF1F4F8), Rgb(0xD5DBE3), BarColours.Dark.Line);
    public static Colours Light { get; } = new(BarColours.Light.Back, Rgb(0x0A579C), Rgb(0x11161C), Rgb(0x38414B), BarColours.Light.Line);

    /// <summary>Draws the moment into the whole of the area.</summary>
    /// <param name="milliseconds">From the first frame.</param>
    /// <param name="still">The finished picture, whatever the moment.</param>
    public static void Draw(Graphics graphics, Size size, double milliseconds, Colours colours, SplashFont font, bool still)
    {
        var at = still ? End : milliseconds;
        graphics.ResetTransform();
        graphics.Clear(colours.Ground);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        using (var box = Box(size)) graphics.Transform = box;

        var line = LineAt(at);
        if (line.Length > 1)
        {
            using var pen = new Pen(colours.Line, 3) { LineJoin = LineJoin.Round };
            graphics.DrawLines(pen, line);
        }
        for (var i = 0; i < Stops.Count; i++) DrawStop(graphics, Stops[i], font.Words[i], at, colours);
        DrawMark(graphics, at, colours);
        var name = Part(at, NameFrom, NameTakes);
        if (name > 0) Fill(graphics, font.Words[^1], colours.Point, name);

        graphics.ResetTransform();
        if (colours.Edge is not { } edge) return;
        graphics.SmoothingMode = SmoothingMode.None;
        using var frame = new SolidBrush(edge);
        graphics.FillRectangles(frame, [new(0, 0, size.Width, 1), new(0, size.Height - 1, size.Width, 1), new(0, 0, 1, size.Height), new(size.Width - 1, 0, 1, size.Height)]);
    }

    /// <summary>The one sentence of a window whose browser is not there yet, in the middle of the page's area.</summary>
    public static void DrawStarting(Graphics graphics, Rectangle area, int dpi, Colours colours, SplashFont font)
    {
        var before = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        var size = 16f * dpi / 96;
        using var words = font.Outline("wayPoint is starting", FontStyle.Regular, size, area.X + area.Width / 2f, area.Y + area.Height / 2f + size / 3);
        using var brush = new SolidBrush(colours.Word);
        graphics.FillPath(brush, words);
        graphics.Restore(before);
    }

    /// <summary>From the page's box to the splash's pixels.</summary>
    public static Matrix Box(Size size)
    {
        var scale = Math.Min(size.Width / (float)Width, size.Height / (float)Height) * BoxScale;
        return new(scale, 0, 0, scale, (size.Width - BoxWidth * scale) / 2, (size.Height - BoxHeight * scale) / 2);
    }

    /// <summary>The line as far as it is drawn, in the page's box. No point before it starts.</summary>
    public static PointF[] LineAt(double milliseconds)
    {
        PointF[] all = [.. Stops.Select(s => s.At), Mark];
        var share = Part(milliseconds, LineFrom, LineTakes);
        if (share <= 0) return [];
        var left = share * all.Zip(all.Skip(1), Length).Sum();
        List<PointF> drawn = [all[0]];
        for (var i = 1; i < all.Length; i++)
        {
            var length = Length(all[i - 1], all[i]);
            if (share < 1 && left < length)
            {
                var part = (float)(left / length);
                drawn.Add(new(all[i - 1].X + (all[i].X - all[i - 1].X) * part, all[i - 1].Y + (all[i].Y - all[i - 1].Y) * part));
                break;
            }
            drawn.Add(all[i]);
            left -= length;
        }
        return [.. drawn];
    }

    /// <summary>How far a point's blink is: 0 at rest, 1 at its height.</summary>
    public static double BlinkAt(Stop stop, double milliseconds)
    {
        var part = Part(milliseconds, stop.Blink, BlinkTakes);
        return part < BlinkRise ? Curve(part / BlinkRise, 0, 0, .394, .44) : 1 - Curve((part - BlinkRise) / (1 - BlinkRise), .256, .42, .668, 1);
    }

    private static void DrawStop(Graphics graphics, Stop stop, GraphicsPath word, double at, Colours colours)
    {
        var come = Coming(Part(at, stop.Come, ComeTakes));
        if (come <= 0) return;
        var before = graphics.Save();
        ScaleAround(graphics, stop.At, PointFrom + (1 - PointFrom) * come);
        Fill(graphics, word, colours.Word, come);
        var blink = BlinkAt(stop, at);
        ScaleAround(graphics, stop.At, 1 + (BlinkScale - 1) * blink);
        PointF[] diamond = [new(stop.At.X, stop.At.Y - Half), new(stop.At.X + Half, stop.At.Y), new(stop.At.X, stop.At.Y + Half), new(stop.At.X - Half, stop.At.Y)];
        using var inside = new SolidBrush(Faded(Between(colours.Ground, colours.Line, blink), come));
        using var around = new Pen(Faded(colours.Point, come), 2) { LineJoin = LineJoin.Round };
        graphics.FillPolygon(inside, diamond);
        graphics.DrawPolygon(around, diamond);
        graphics.Restore(before);
    }

    /// <summary>The wayPoint mark of design-system/brand/mark.svg: four triangles around a round hole.</summary>
    private static void DrawMark(Graphics graphics, double at, Colours colours)
    {
        var come = Coming(Part(at, MarkFrom, MarkTakes));
        if (come <= 0) return;
        var before = graphics.Save();
        ScaleAround(graphics, Mark, MarkSmall + (1 - MarkSmall) * come);
        using (var ground = new SolidBrush(Faded(colours.Ground, come)))
            graphics.FillEllipse(ground, Mark.X - MarkGround, Mark.Y - MarkGround, 2 * MarkGround, 2 * MarkGround);
        graphics.TranslateTransform(Mark.X, Mark.Y);
        graphics.ScaleTransform(MarkSize / 256, MarkSize / 256);
        // Each part reaches 120 from the middle along two axes; the hole is a quarter of a round of 30.
        foreach (var part in MarkParts)
        {
            using var shape = new GraphicsPath();
            shape.AddLine(part.Across * 120, 0, part.Across * 30, 0);
            shape.AddArc(-30, -30, 60, 60, part.Arc, part.Sweep);
            shape.AddLine(0, part.Down * 30, 0, part.Down * 120);
            shape.CloseFigure();
            var square = new RectangleF(Math.Min(0, part.Across * 120), Math.Min(0, part.Down * 120), 120, 120);
            PointF Corner(PointF share) => new(square.X + share.X * 120, square.Y + share.Y * 120);
            using var brush = new LinearGradientBrush(Corner(part.From), Corner(new(1 - part.From.X, 1 - part.From.Y)),
                Faded(Rgb(part.First), come), Faded(Rgb(part.Last), come)) { WrapMode = WrapMode.TileFlipXY };
            graphics.FillPath(brush, shape);
        }
        graphics.Restore(before);
    }

    /// <param name="Across">With <paramref name="Down"/>, the quarter it stands in.</param>
    /// <param name="Arc">Where its piece of the hole starts and which way it goes, in degrees.</param>
    /// <param name="From">The corner of its square where the first colour stands.</param>
    public sealed record MarkPart(int Across, int Down, int Arc, int Sweep, PointF From, int First, int Last);

    public static IReadOnlyList<MarkPart> MarkParts { get; } =
    [
        new(-1, -1, 180, 90, new(0, 0), 0xA9D8FF, 0x5FAEF0),
        new(1, -1, 0, -90, new(1, 0), 0x5FAEF0, 0x1F7BCB),
        new(-1, 1, 180, -90, new(0, 1), 0x2C86D3, 0x0B66B8),
        new(1, 1, 0, 90, new(1, 1), 0x0A4F8F, 0x0B66B8),
    ];

    private static void Fill(Graphics graphics, GraphicsPath word, Color colour, double opacity)
    {
        using var brush = new SolidBrush(Faded(colour, opacity));
        graphics.FillPath(brush, word);
    }

    private static void ScaleAround(Graphics graphics, PointF at, double scale)
    {
        graphics.TranslateTransform(at.X, at.Y);
        graphics.ScaleTransform((float)scale, (float)scale);
        graphics.TranslateTransform(-at.X, -at.Y);
    }

    private static double Part(double at, int from, int takes) => Math.Clamp((at - from) / takes, 0, 1);
    private static double Coming(double part) => Curve(part, .22, .9, .24, 1);
    private static double Length(PointF a, PointF b) => Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

    /// <summary>The style sheet's cubic-bezier: how far a movement is at a share of its time.</summary>
    private static double Curve(double time, double x1, double y1, double x2, double y2)
    {
        if (time <= 0) return 0;
        if (time >= 1) return 1;
        static double On(double t, double a, double b) => 3 * (1 - t) * (1 - t) * t * a + 3 * (1 - t) * t * t * b + t * t * t;
        var (low, high) = (0.0, 1.0);
        for (var i = 0; i < 30; i++)
        {
            var middle = (low + high) / 2;
            if (On(middle, x1, x2) < time) low = middle;
            else high = middle;
        }
        return On(low, y1, y2);
    }

    private static Color Faded(Color colour, double opacity) => Color.FromArgb((int)Math.Round(255 * Math.Clamp(opacity, 0, 1)), colour);

    private static Color Between(Color from, Color to, double part)
    {
        int Mixed(byte a, byte b) => (int)Math.Round(a + (b - a) * part);
        return Color.FromArgb(Mixed(from.R, to.R), Mixed(from.G, to.G), Mixed(from.B, to.B));
    }

    private static Color Rgb(int value) => Color.FromArgb(unchecked((int)0xFF000000) | value);
}

/// <summary>
/// B612 for the splash, from the program's own file: loaded into this process's memory, installed nowhere. The words are
/// made into outlines once, in the page's box.
/// </summary>
internal sealed class SplashFont : IDisposable
{
    public const string Regular = "B612-Regular.ttf", Bold = "B612-Bold.ttf";
    private readonly PrivateFontCollection _own = new();
    private readonly FontFamily[] _families = [];
    /// <summary>
    /// The program's own two files, read once and kept to its end: GDI+ reads the font from this memory.
    /// </summary>
    private static readonly ConcurrentDictionary<string, (IntPtr At, int Length)> Kept = new();

    /// <param name="open">Gives a font file by its name; null is the program's own.</param>
    public SplashFont(Func<string, Stream?>? open = null)
    {
        try
        {
            foreach (var name in new[] { Regular, Bold })
            {
                var (at, length) = open is null ? Kept.GetOrAdd(name, n => Copied(typeof(SplashFont).Assembly.GetManifestResourceStream(n))) : Copied(open(name));
                _own.AddMemoryFont(at, length);
            }
            _families = _own.Families;
            Family = _families.Single(f => f.IsStyleAvailable(FontStyle.Regular) && f.IsStyleAvailable(FontStyle.Bold));
        }
        // Without its font the picture still comes, in Windows' own.
        catch (Exception)
        {
            using var own = SystemFonts.MessageBoxFont!;
            // One of its own: the font's goes with the font.
            _families = [.. _families, Family = new FontFamily(own.Name)];
        }
        Words = [.. SplashDrawing.Stops.Select(s => Outline(s.Word, FontStyle.Regular, SplashDrawing.WordSize, s.At.X, s.Baseline)),
            Outline(SplashDrawing.Name, FontStyle.Bold, SplashDrawing.NameSize, SplashDrawing.Mark.X, SplashDrawing.NameBaseline)];
    }

    private static (IntPtr At, int Length) Copied(Stream? font)
    {
        using var file = font ?? throw new FileNotFoundException();
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        var memory = Marshal.AllocCoTaskMem(bytes.Length);
        Marshal.Copy(bytes, 0, memory, bytes.Length);
        return (memory, bytes.Length);
    }

    public FontFamily Family { get; }

    /// <summary>The four words in their order, then the name.</summary>
    public IReadOnlyList<GraphicsPath> Words { get; }

    /// <summary>The words' outlines, their middle at x and their feet on the line.</summary>
    public GraphicsPath Outline(string word, FontStyle style, float size, float x, float baseline)
    {
        using var format = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center };
        var path = new GraphicsPath(FillMode.Winding);
        var top = baseline - size * Family.GetCellAscent(style) / Family.GetEmHeight(style);
        path.AddString(word, Family, (int)style, size, new PointF(x, top), format);
        return path;
    }

    public void Dispose()
    {
        foreach (var word in Words) word.Dispose();
        // Before the collection they point into.
        foreach (var family in _families) family.Dispose();
        _own.Dispose();
    }
}
