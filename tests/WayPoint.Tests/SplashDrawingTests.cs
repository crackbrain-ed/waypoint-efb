using System.Drawing;
using System.Drawing.Text;
using System.Globalization;
using System.Text.RegularExpressions;
using WayPoint.App;

namespace WayPoint.Tests;

/// <summary>The splash's drawing, without a window: the same picture as the page's, sharp at every scale, still when asked.</summary>
public sealed class SplashDrawingTests : IDisposable
{
    private readonly SplashFont _font = new();
    public void Dispose() => _font.Dispose();

    private static readonly string Root = Folder();
    private static readonly string Page = File.ReadAllText(Path.Combine(Root, "src", "web", "index.html"));
    private static readonly string Style = File.ReadAllText(Path.Combine(Root, "src", "web", "public", "start.css"));

    private static string Folder()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        return root!.FullName;
    }

    private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);
    private static string Found(string text, string pattern)
    {
        var match = Regex.Match(text, pattern);
        Assert.True(match.Success, pattern);
        return match.Groups[1].Value;
    }

    private static Size At(int percent) => new((int)Math.Round(SplashDrawing.Width * percent / 100.0), (int)Math.Round(SplashDrawing.Height * percent / 100.0));

    private Bitmap Picture(double at, bool still = false, int percent = 100, SplashDrawing.Colours? colours = null, SplashFont? font = null)
    {
        var size = At(percent);
        var picture = new Bitmap(size.Width, size.Height);
        using var graphics = Graphics.FromImage(picture);
        SplashDrawing.Draw(graphics, size, at, colours ?? SplashDrawing.Dark, font ?? _font, still);
        return picture;
    }

    private static int[] Pixels(Bitmap picture)
    {
        var all = new int[picture.Width * picture.Height];
        for (var y = 0; y < picture.Height; y++)
            for (var x = 0; x < picture.Width; x++) all[y * picture.Width + x] = picture.GetPixel(x, y).ToArgb();
        return all;
    }

    private static PointF OnScreen(PointF at, Size size)
    {
        using var box = SplashDrawing.Box(size);
        PointF[] points = [at];
        box.TransformPoints(points);
        return points[0];
    }

    [Fact]
    public void The_points_the_words_and_the_mark_are_those_of_the_page()
    {
        var words = Regex.Matches(Page, "<text (?:class=\"([^\"]*)\" )?x=\"(\\d+)\" y=\"(\\d+)\">([^<]+)</text>");
        // On a narrow picture, whose word sizes the splash has, the low words stand lower.
        var lower = Number(Found(Style, @"\.start-low \{ transform: translateY\((\d+)px\)"));
        var told = words.Select(m => (m.Groups[4].Value, Number(m.Groups[2].Value), Number(m.Groups[3].Value) + (m.Groups[1].Value.Contains("start-low") ? lower : 0)));
        Assert.Equal(told, SplashDrawing.Stops.Select(s => (s.Word, s.At.X, s.Baseline)).Append((SplashDrawing.Name, SplashDrawing.Mark.X, SplashDrawing.NameBaseline)));

        var line = Found(Page, "class=\"start-line\" d=\"([^\"]+)\"");
        Assert.Equal(line, "M" + string.Join('L', SplashDrawing.LineAt(SplashDrawing.End).Select(p => $"{p.X} {p.Y}")));
        var half = SplashDrawing.Half;
        Assert.Equal(Regex.Matches(Page, "<path d=\"(M\\d+ \\d+l[^\"]+)\"/><text").Select(m => m.Groups[1].Value),
            SplashDrawing.Stops.Select(s => $"M{s.At.X} {s.At.Y - half}l{half} {half}l-{half} {half}l-{half} -{half}z"));
        Assert.Equal($"0 0 {SplashDrawing.BoxWidth} {SplashDrawing.BoxHeight}", Found(Page, "class=\"start-drawing\" viewBox=\"([^\"]+)\""));
        var (mark, size) = (SplashDrawing.Mark, SplashDrawing.MarkSize);
        Assert.Contains($"<circle cx=\"{mark.X}\" cy=\"{mark.Y}\" r=\"{SplashDrawing.MarkGround}\"/>", Page);
        Assert.Contains($"x=\"{mark.X - size / 2}\" y=\"{mark.Y - size / 2}\" width=\"{size}\" height=\"{size}\"", Page);
        Assert.Contains("aria-label=\"wayPoint is starting\"", Page);
    }

    [Fact]
    public void The_marks_colours_are_those_of_the_page()
    {
        var told = Regex.Matches(Page, "x1=\"(\\d)\" y1=\"(\\d)\" x2=\"(\\d)\" y2=\"(\\d)\"><stop offset=\"0\" stop-color=\"#(\\w{6})\"/><stop offset=\"1\" stop-color=\"#(\\w{6})\"/>")
            .Select(m => (Number(m.Groups[1].Value), Number(m.Groups[2].Value), m.Groups[5].Value, m.Groups[6].Value));
        Assert.Equal(told, SplashDrawing.MarkParts.Select(p => (p.From.X, p.From.Y, $"{p.First:X6}", $"{p.Last:X6}")));
        Assert.Contains("<circle cx=\"128\" cy=\"128\" r=\"30\" fill=\"#000\"/>", Page);
    }

    [Fact]
    public void The_times_and_the_sizes_are_those_of_the_page()
    {
        Assert.Contains($".start-line {{ animation: start-draw {SplashDrawing.LineTakes}ms linear {SplashDrawing.LineFrom}ms both; }}", Style);
        Assert.Contains($".start-point {{ animation: start-come {SplashDrawing.ComeTakes}ms cubic-bezier(.22, .9, .24, 1) both; --start-from: .3; }}", Style);
        Assert.Contains($".start-point path {{ animation: start-blink {SplashDrawing.BlinkTakes}ms both; }}", Style);
        for (var i = 0; i < SplashDrawing.Stops.Count; i++)
        {
            var stop = SplashDrawing.Stops[i];
            Assert.Contains($".start-point-{i + 1} {{ transform-origin: {stop.At.X}px {stop.At.Y}px; animation-delay: {stop.Come}ms; }}", Style);
            Assert.Contains($".start-point-{i + 1} path {{ animation-delay: {stop.Blink}ms; }}", Style);
        }
        Assert.Contains($"animation: start-come {SplashDrawing.MarkTakes}ms cubic-bezier(.22, .9, .24, 1) {SplashDrawing.MarkFrom}ms both; --start-from: .4;", Style);
        Assert.Contains($".start-name {{ animation: start-show {SplashDrawing.NameTakes}ms linear {SplashDrawing.NameFrom}ms both; }}", Style);
        Assert.Contains("from { fill: var(--start-ground); transform: none; animation-timing-function: cubic-bezier(0, 0, .394, .44); }", Style);
        Assert.Contains("19.4% { fill: var(--start-line); transform: scale(1.45); animation-timing-function: cubic-bezier(.256, .42, .668, 1); }", Style);
        Assert.Equal((0.194, 1.45, 0.3, 0.4), (SplashDrawing.BlinkRise, SplashDrawing.BlinkScale, SplashDrawing.PointFrom, SplashDrawing.MarkSmall));
        Assert.Contains($"The last one ends at {SplashDrawing.End / 1000.0:0.00} s", Style.Replace(',', '.'));
        Assert.Equal(SplashDrawing.End, new[] { SplashDrawing.LineFrom + SplashDrawing.LineTakes, SplashDrawing.MarkFrom + SplashDrawing.MarkTakes,
            SplashDrawing.NameFrom + SplashDrawing.NameTakes, SplashDrawing.Stops.Max(s => s.Blink + SplashDrawing.BlinkTakes) }.Max());

        var narrow = Style[Style.IndexOf("@media (max-width: 700px)", StringComparison.Ordinal)..];
        Assert.Equal(SplashDrawing.WordSize, Number(Found(narrow, @"\.start-drawing text \{ font-size: (\d+)px")));
        Assert.Equal(SplashDrawing.NameSize, Number(Found(narrow, @"\.start-name \{ font-size: (\d+)px")));
        Assert.Contains("stroke: var(--start-line); stroke-width: 3;", Style);
        Assert.Contains("stroke: var(--start-point); stroke-width: 2;", Style);
    }

    [Fact]
    public void The_colours_are_those_of_the_page_and_the_ground_is_the_windows()
    {
        var parts = Style.Split("@media (prefers-color-scheme: light)");
        foreach (var (text, set, bar) in new[] { (parts[0], SplashDrawing.Dark, BarColours.Dark), (parts[1], SplashDrawing.Light, BarColours.Light) })
        {
            int Told(string name) => int.Parse(Found(text, $"--start-{name}: #([0-9A-Fa-f]{{6}})"), NumberStyles.HexNumber);
            Assert.Equal([Told("ground"), Told("line"), Told("point"), Told("word")],
                new[] { set.Ground, set.Line, set.Point, set.Word }.Select(c => c.ToArgb() & 0xFFFFFF));
            Assert.Equal((bar.Back, bar.Line), (set.Ground, set.Edge));
        }
    }

    [Fact]
    public void Both_font_files_are_the_design_systems_and_nothing_is_installed()
    {
        static string[] Installed()
        {
            using var fonts = new InstalledFontCollection();
            return [.. fonts.Families.Select(f => f.Name)];
        }
        var before = Installed();
        foreach (var name in new[] { SplashFont.Regular, SplashFont.Bold })
        {
            using var own = typeof(SplashFont).Assembly.GetManifestResourceStream(name)!;
            var bytes = new byte[own.Length];
            own.ReadExactly(bytes);
            Assert.True(bytes.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(Root, "design-system", "line", "fonts", name))), name);
        }
        using (var font = new SplashFont())
        {
            Assert.Equal("B612", font.Family.Name);
            Assert.Equal(before, Installed());
        }
        Assert.Equal(before, Installed());
    }

    [Fact]
    public void Without_a_usable_font_file_the_words_come_in_windows_own()
    {
        foreach (var (open, damaged) in new (Func<string, Stream?>, bool)[] { (_ => null, false), (_ => new MemoryStream([1, 2, 3]), true), (_ => throw new IOException("example"), false) })
        {
            using var font = new SplashFont(open);
            // GDI+ takes three bytes for a font without a word, and while B612 is loaded elsewhere in the program it answers with that.
            if (!damaged || font.Family.Name != "B612") Assert.Equal(SystemFonts.MessageBoxFont!.FontFamily.Name, font.Family.Name);
            Assert.All(font.Words, w => Assert.True(w.PointCount > 0));
            using var picture = Picture(0, still: true, font: font);
            Assert.Equal(SplashDrawing.Dark.Ground.ToArgb(), picture.GetPixel(2, 2).ToArgb());
        }
    }

    [Theory]
    [InlineData(100)]
    [InlineData(125)]
    [InlineData(150)]
    [InlineData(175)]
    [InlineData(200)]
    public void At_every_scale_the_words_stay_inside_and_apart_and_the_line_ends_on_its_points(int percent)
    {
        var size = At(percent);
        using var box = SplashDrawing.Box(size);
        var words = _font.Words.Select(w => w.GetBounds(box)).ToList();
        var inside = new RectangleF(1, 1, size.Width - 2, size.Height - 2);
        for (var i = 0; i < words.Count; i++)
        {
            Assert.True(inside.Contains(words[i]), $"word {i}: {words[i]}");
            for (var j = 0; j < i; j++) Assert.False(words[i].IntersectsWith(words[j]), $"words {j} and {i}");
        }

        using var picture = Picture(0, still: true, percent);
        var scale = SplashDrawing.BoxScale * percent / 100;
        // The point's own outline, as drawn, stands around the place where the line's piece ends.
        foreach (var stop in SplashDrawing.Stops)
        {
            var at = OnScreen(stop.At, size);
            var reach = (int)Math.Ceiling(14 * scale);
            var seen = new List<Point>();
            for (var y = (int)at.Y - reach; y <= at.Y + reach; y++)
                for (var x = (int)at.X - reach; x <= at.X + reach; x++)
                    // The point is grey, the line is blue.
                    if (picture.GetPixel(x, y) is var c && c.R > 150 && c.B - c.R < 30) seen.Add(new(x, y));
            Assert.NotEmpty(seen);
            Assert.InRange((seen.Min(p => p.X) + seen.Max(p => p.X) + 1) / 2f - at.X, -1, 1);
            Assert.InRange((seen.Min(p => p.Y) + seen.Max(p => p.Y) + 1) / 2f - at.Y, -1, 1);
            Assert.Equal(SplashDrawing.Dark.Ground.ToArgb(), picture.GetPixel((int)at.X, (int)at.Y).ToArgb());
        }
        for (var i = 1; i < SplashDrawing.Stops.Count; i++)
        {
            var (from, to) = (OnScreen(SplashDrawing.Stops[i - 1].At, size), OnScreen(SplashDrawing.Stops[i].At, size));
            var (x, y) = ((int)((from.X + to.X) / 2), (int)((from.Y + to.Y) / 2));
            // The line is two pixels wide at 100 %, so none of them need be all of its colour.
            Assert.Contains(Enumerable.Range(0, 9), n => picture.GetPixel(x - 1 + n % 3, y - 1 + n / 3) is { R: > 95, G: > 140, B: > 175 });
        }
        Assert.Equal(SplashDrawing.Mark, SplashDrawing.LineAt(SplashDrawing.End)[^1]);
    }

    [Fact]
    public void The_first_frame_is_the_ground_alone_in_dark_and_light()
    {
        foreach (var colours in new[] { SplashDrawing.Dark, SplashDrawing.Light })
        {
            using var bare = Picture(0, colours: colours with { Edge = null });
            Assert.Equal([colours.Ground.ToArgb()], Pixels(bare).Distinct());
            using var first = Picture(0, colours: colours);
            foreach (var (x, y) in new[] { (1, 1), (first.Width - 2, 1), (1, first.Height - 2), (first.Width - 2, first.Height - 2) })
                Assert.Equal(colours.Ground.ToArgb(), first.GetPixel(x, y).ToArgb());
            foreach (var (x, y) in new[] { (0, 0), (first.Width - 1, 0), (0, first.Height - 1), (first.Width - 1, first.Height - 1) })
                Assert.Equal(colours.Edge!.Value.ToArgb(), first.GetPixel(x, y).ToArgb());
        }
    }

    [Fact]
    public void Still_is_the_finished_picture_at_every_moment()
    {
        using var finished = Picture(1500);
        var pixels = Pixels(finished);
        foreach (var at in new[] { -5.0, 0, 300, 1500, 1e9 })
        {
            using var still = Picture(at, still: true);
            Assert.Equal(pixels, Pixels(still));
        }
        using var resting = Picture(SplashDrawing.End);
        Assert.Equal(pixels, Pixels(resting));
        using var before = Picture(SplashDrawing.End - 100);
        Assert.NotEqual(pixels, Pixels(before));
    }

    [Fact]
    public void Each_point_changes_its_light_once_and_no_place_more_than_three_times_in_a_second()
    {
        var size = At(100);
        var places = SplashDrawing.Stops.Select(s => OnScreen(s.At, size)).ToList();
        var light = places.Select(_ => new List<int>()).ToList();
        for (var at = 0; at <= SplashDrawing.End + 200; at += 16)
        {
            using var picture = Picture(at);
            for (var i = 0; i < places.Count; i++) light[i].Add(picture.GetPixel((int)places[i].X, (int)places[i].Y).B);
        }
        foreach (var one in light)
        {
            var top = one.IndexOf(one.Max());
            Assert.True(one[top] > 200, "it blinks");
            Assert.Equal(one[..(top + 1)].Order(), one[..(top + 1)]);
            Assert.Equal(one[top..].OrderDescending(), one[top..]);
            Assert.Equal((SplashDrawing.Dark.Ground.B, SplashDrawing.Dark.Ground.B), (one[0], one[^1]));
        }
        // One after another, as the line reaches them.
        var tops = light.Select(one => one.IndexOf(one.Max())).ToList();
        Assert.Equal(tops.Order().Distinct(), tops);
    }

    [Theory]
    [InlineData(96)]
    [InlineData(144)]
    [InlineData(192)]
    public void The_sentence_of_a_window_without_a_page_stands_in_the_middle_of_its_area(int dpi)
    {
        foreach (var colours in new[] { SplashDrawing.Dark, SplashDrawing.Light })
        {
            var area = new Rectangle(0, 36 * dpi / 96, 1024, 600);
            using var picture = new Bitmap(1024, area.Bottom);
            using (var graphics = Graphics.FromImage(picture))
            {
                graphics.Clear(colours.Ground);
                SplashDrawing.DrawStarting(graphics, area, dpi, colours, _font);
            }
            var ground = colours.Ground.ToArgb();
            var seen = Pixels(picture).Select((c, i) => (Colour: c, At: new Point(i % picture.Width, i / picture.Width))).Where(p => p.Colour != ground).ToList();
            Assert.Contains(seen, p => p.Colour == colours.Word.ToArgb());
            var (left, right, top, bottom) = (seen.Min(p => p.At.X), seen.Max(p => p.At.X), seen.Min(p => p.At.Y), seen.Max(p => p.At.Y));
            var scale = dpi / 96f;
            Assert.InRange((left + right) / 2f - 512, -3 * scale, 3 * scale);
            Assert.InRange((top + bottom) / 2f - (area.Y + 300), -5 * scale, 5 * scale);
            // The width of the very sentence in B612.
            using var words = _font.Outline("wayPoint is starting", FontStyle.Regular, 16 * scale, 0, 0);
            Assert.InRange(right - left + 1 - words.GetBounds().Width, -2, 3);
        }
    }

    [Fact]
    public void The_line_grows_with_the_time_and_never_past_its_end()
    {
        static double Length(PointF[] line) => line.Zip(line.Skip(1), (a, b) => Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2))).Sum();
        Assert.Empty(SplashDrawing.LineAt(SplashDrawing.LineFrom));
        var whole = Length(SplashDrawing.LineAt(5000));
        for (var share = 0.1; share < 1; share += 0.1)
            Assert.Equal(share, Length(SplashDrawing.LineAt(SplashDrawing.LineFrom + share * SplashDrawing.LineTakes)) / whole, 0.001);
    }
}
