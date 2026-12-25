using System.Drawing;
using WayPoint.App;

namespace WayPoint.Tests;

public sealed class WindowPlaceTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private static ScreenArea Screen(int x, int y, int width, int height, int dpi = 96, bool primary = false) =>
        new(new(x, y, width, height), new(x, y, width, height - 40), dpi, primary);

    /// <summary>A frame as the window's: 8 at each side, 8 below and a 36 bar, scaled.</summary>
    private static Size Frame(int dpi) => new(16 * dpi / 96, 44 * dpi / 96);

    private static readonly ScreenArea Main = Screen(0, 0, 2560, 1440, primary: true);
    private static readonly ScreenArea Second = Screen(2560, 0, 2560, 1440);

    [Theory]
    [InlineData(96, 1296, 844)]
    [InlineData(144, 1944, 1266)]
    public void W1_nothing_saved_gives_the_first_size_centred_on_the_main_screen(int dpi, int width, int height)
    {
        var screen = Screen(0, 0, 3840, 2160, dpi, primary: true);
        var placed = WindowPlace.For(null, [Second, screen], Frame);
        Assert.Equal(new Size(width, height), placed.Window.Size);
        Assert.Equal(new Point((3840 - width) / 2, (2120 - height) / 2), placed.Window.Location);
        Assert.Equal(new Size(1024 * dpi / 96 + Frame(dpi).Width, 768 * dpi / 96 + Frame(dpi).Height), placed.Minimum);
        Assert.False(placed.Maximised);
        Assert.False(placed.FullScreen);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void W2_a_place_on_a_second_screen_that_is_there_is_kept(bool maximised, bool full)
    {
        var placed = WindowPlace.For(new(2700, 100, 1400, 900, maximised, full, false), [Main, Second], Frame);
        Assert.Equal(new Rectangle(2700, 100, 1416, 944), placed.Window);
        Assert.Equal((maximised, full), (placed.Maximised, placed.FullScreen));
    }

    [Fact]
    public void W3_a_screen_that_is_gone_gives_the_main_one_with_the_size_and_no_full_screen()
    {
        var placed = WindowPlace.For(new(2700, 100, 1400, 900, true, true, false), [Main], Frame);
        Assert.Equal(new Size(1416, 944), placed.Window.Size);
        Assert.Equal(new Point((2560 - 1416) / 2, (1400 - 944) / 2), placed.Window.Location);
        Assert.Equal((false, false), (placed.Maximised, placed.FullScreen));
    }

    [Fact]
    public void W4_a_file_that_is_missing_or_damaged_reads_as_nothing_and_a_saved_one_reads_back()
    {
        var log = new List<string>();
        var file = new WindowFile(_folder.Path, log.Add);
        Assert.Null(file.Load());
        var path = Path.Combine(_folder.Path, "window.json");
        foreach (var damaged in new[]
        {
            "", "not json", "null", "[]", "{}", """{"x":1,"y":1,"width":0,"height":700}""",
            """{"x":1,"y":1,"width":-5,"height":700}""", """{"x":1,"y":1,"width":1e999,"height":700}""",
        })
        {
            File.WriteAllText(path, damaged);
            Assert.Null(new WindowFile(_folder.Path, log.Add).Load());
        }
        var saved = new SavedWindow(-1200, 40, 1100.5, 800, true, false, true, "light", true);
        file.Save(saved);
        Assert.Equal(saved, new WindowFile(_folder.Path, log.Add).Load());
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void W4_only_a_changed_value_is_written_and_a_failed_write_is_one_line()
    {
        var log = new List<string>();
        var file = new WindowFile(_folder.Path, log.Add);
        var saved = new SavedWindow(10, 20, 1100, 800, false, false, false);
        file.Save(saved);
        var path = Path.Combine(_folder.Path, "window.json");
        File.Delete(path);
        file.Save(saved);
        Assert.False(File.Exists(path));
        file.Save(saved with { ToldTray = true });
        Assert.True(File.Exists(path));
        Assert.Empty(log);

        var blocked = Path.Combine(_folder.Path, "a file");
        File.WriteAllText(blocked, "");
        new WindowFile(blocked, log.Add).Save(saved);
        Assert.Single(log);
    }

    [Fact]
    public void W5_a_size_below_the_minimum_is_raised()
    {
        var placed = WindowPlace.For(new(100, 100, 500, 400, false, false, false), [Main], Frame);
        Assert.Equal(new Size(1040, 812), placed.Window.Size);
    }

    [Fact]
    public void W5_a_screen_smaller_than_the_minimum_caps_window_and_minimum_to_its_work_area()
    {
        var small = Screen(0, 0, 1280, 720, 144, primary: true);
        var placed = WindowPlace.For(null, [small], Frame);
        Assert.Equal(small.Work, placed.Window);
        Assert.Equal(small.Work.Size, placed.Minimum);
    }

    [Theory]
    [InlineData(2000, 1000, 2560 - 1296, 1400 - 844)]
    [InlineData(-600, -30, 0, 0)]
    public void W5_a_window_half_outside_is_moved_in(int x, int y, int left, int top)
    {
        var placed = WindowPlace.For(new(x, y, 1280, 800, false, false, false), [Main], Frame);
        Assert.Equal(new Point(left, top), placed.Window.Location);
    }

    [Theory]
    [InlineData(96, 608, 246)]
    [InlineData(144, 912, 369)]
    [InlineData(192, 1216, 492)]
    public void S1_the_splash_stands_in_the_middle_of_the_main_screen_when_nothing_is_saved(int dpi, int width, int height)
    {
        var screen = Screen(0, 0, 3840, 2160, dpi, primary: true);
        Assert.Equal(new Rectangle((3840 - width) / 2, (2120 - height) / 2, width, height), WindowPlace.Splash(null, [Second, screen], Frame));
    }

    [Fact]
    public void S1_with_two_scales_the_splash_stands_in_the_middle_of_the_screen_the_window_opens_on()
    {
        var second = Screen(2560, -300, 3840, 2160, 144);
        foreach (var saved in new SavedWindow[] { new(3000, 100, 1280, 800, false, false, false), new(3000, 100, 1280, 800, true, false, false) })
        {
            var splash = WindowPlace.Splash(saved, [Main, second], Frame);
            Assert.True(second.Work.Contains(WindowPlace.For(saved, [Main, second], Frame).Window));
            Assert.Equal(new Size(912, 369), splash.Size);
            Assert.InRange(splash.X + splash.Width / 2.0 - (second.Work.X + second.Work.Width / 2.0), -1, 1);
            Assert.InRange(splash.Y + splash.Height / 2.0 - (second.Work.Y + second.Work.Height / 2.0), -1, 1);
        }
        Assert.True(Main.Work.Contains(WindowPlace.Splash(new(3000, 100, 1280, 800, false, false, false), [Main], Frame)));
    }

    [Theory]
    [InlineData("""{"x":2147483647,"y":2147483647,"width":1e300,"height":1e300}""")]
    [InlineData("""{"x":-2147483648,"y":-2147483648,"width":0.001,"height":0.001}""")]
    [InlineData("""{"x":-90000,"y":5,"width":1280,"height":800,"theme":"dark"}""")]
    [InlineData("""{"width":1280,"height":800}""")]
    [InlineData("""{"x":5,"width":-1,"height":800}""")]
    public void S1_a_damaged_place_leaves_the_splash_whole_inside_a_work_area(string damaged)
    {
        File.WriteAllText(Path.Combine(_folder.Path, "window.json"), damaged);
        var saved = new WindowFile(_folder.Path, _ => { }).Load();
        ScreenArea[] screens = [Main, Second];
        var splash = WindowPlace.Splash(saved, screens, Frame);
        Assert.Equal(new Size(608, 246), splash.Size);
        Assert.Contains(screens, s => s.Work.Contains(splash));
        var small = Screen(0, 0, 800, 200, 192, primary: true);
        Assert.Equal(small.Work, WindowPlace.Splash(saved, [small], Frame));
    }

    [Theory]
    [InlineData("\"dark\"", "dark")]
    [InlineData("\"light\"", "light")]
    [InlineData("null", null)]
    [InlineData("\"Dark\"", null)]
    [InlineData("\"<b>dark</b>\"", null)]
    [InlineData("long", null)]
    public void S1_the_kept_theme_is_dark_light_or_nothing_and_the_file_is_written_clean(string told, string? kept)
    {
        var path = Path.Combine(_folder.Path, "window.json");
        if (told == "long") told = $"\"{new string('d', 10_000)}\"";
        File.WriteAllText(path, $$"""{"x":1,"y":2,"width":1280,"height":800,"theme":{{told}}}""");
        var file = new WindowFile(_folder.Path, _ => { });
        var saved = file.Load();
        Assert.Equal(new SavedWindow(1, 2, 1280, 800, false, false, false, kept), saved);
        file.Save(saved!);
        var written = File.ReadAllText(path);
        Assert.InRange(written.Length, 1, 300);
        Assert.Equal(kept is not null, written.Replace(" ", "").Contains($"\"theme\":\"{kept}\""));
        if (kept is null && told != "null") Assert.DoesNotContain("theme", written);
    }
}
