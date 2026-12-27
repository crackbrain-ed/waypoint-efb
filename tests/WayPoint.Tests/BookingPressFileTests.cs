using WayPoint.Core.Booking;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The note of presses that may have booked: one for each site, and nothing presses while it can't be used.</summary>
public sealed class BookingPressFileTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly List<string> _log = [];
    public void Dispose() => _folder.Dispose();

    private string At_ => Path.Combine(_folder.Path, BookingPressFile.FileName);
    private BookingPressFile New(string? folder = null) => new(folder ?? _folder.Path, _log.Add);
    private static BookingPress Press(double t, string host = "airline.example", string from = "XEXA", string to = "XEXB") => new("vamsys", host, from, to, At(t));

    [Fact]
    public void One_press_for_each_site_is_kept_until_its_own_time_ends_it()
    {
        var file = New();
        // A time finer than a second, and not in UTC, is the same one after it was read.
        var press = Press(1) with { At = At(1).AddTicks(1234567).ToOffset(TimeSpan.FromHours(2)) };
        Assert.True(file.Add(press));
        // A2a-R3: the site has one, whatever the letter case or the route.
        Assert.False(file.Add(Press(2, "AIRLINE.example", "XEXC", "XEXD")));
        Assert.True(file.Add(Press(3, "other.example")));
        file = New();
        Assert.Equal((press, Press(3, "other.example")), (file.Of("Airline.Example"), file.Of("other.example")));
        Assert.True(file.Of("airline.example")!.At.EqualsExact(press.At));
        // The same moment written otherwise, and a moment beside it, are other presses.
        file.End(press.At.ToUniversalTime());
        file.End(press.At.AddTicks(1));
        Assert.NotNull(file.Of("airline.example"));
        file.End(press.At);
        Assert.Null(New().Of("airline.example"));
        Assert.NotNull(New().Of("other.example"));
        Assert.Empty(_log);
    }

    /// <summary>A2a-R3: "www." makes no other site, whichever of the two the file has. Any other host does.</summary>
    [Theory]
    [InlineData("airline.example", "www.airline.example")]
    [InlineData("WWW.airline.example", "airline.example")]
    public void With_and_without_www_is_one_site(string kept, string typed)
    {
        Assert.True(New().Add(Press(1, kept)));
        var file = New();
        Assert.Equal(At(1), file.Of(typed)?.At);
        Assert.False(file.Add(Press(2, typed)));
        Assert.True(file.Keep(Press(2, typed)));
        Assert.Equal(At(1), New().Of(typed)!.At);
        foreach (var other in new[] { "crew.airline.example", "www2.airline.example", "wwwairline.example" }) Assert.Null(file.Of(other));
        file.End(At(1));
        Assert.Null(New().Of(kept));
    }

    /// <summary>A2a-R6: what can't be written is not pressed, and nothing of it is held.</summary>
    [Fact]
    public void A_press_that_can_t_be_written_is_none()
    {
        var folder = Path.Combine(_folder.Path, "taken");
        File.WriteAllText(folder, "a file where the folder would be");
        var file = New(folder);
        Assert.False(file.Add(Press(1)));
        Assert.Equal((null, PressNote.Read), (file.Of("airline.example"), file.Note));
        // One of a flight that goes is still held in this run, and that it would be forgotten is said. It is written once that works.
        Assert.False(file.Keep(Press(2)));
        Assert.NotNull(file.Of("airline.example"));
        File.Delete(folder);
        file.Again();
        Assert.Equal(Press(2), New(folder).Of("airline.example"));
    }

    [Fact]
    public void What_a_flight_leaves_never_takes_the_place_of_a_press_that_is_there()
    {
        var file = New();
        Assert.True(file.Keep(Press(1)));
        Assert.True(file.Keep(Press(1)));
        Assert.True(file.Keep(Press(2, from: "XEXC")));
        Assert.Equal(Press(1), New().Of("airline.example"));
    }

    public static TheoryData<string> Broken => ["", "{", "null", "[null]", "{}", "\"XEXA\"", """[{"plugin":"vamsys","host":"airline.example","from":"XEXA","to":"XEXB"}]""",
        """[{"plugin":"vamsys","from":"XEXA","to":"XEXB","at":"2026-01-10T10:00:01+00:00"}]"""];

    /// <summary>A2a-R7: a file that says nothing is not an empty one, and it is left as it is.</summary>
    [Theory]
    [MemberData(nameof(Broken))]
    public void A_file_that_can_t_be_read_allows_nothing_and_stays(string text)
    {
        File.WriteAllText(At_, text);
        for (var run = 0; run < 2; run++)
        {
            var file = New();
            Assert.Equal(PressNote.CantRead, file.Note);
            Assert.False(file.Add(Press(1, "other.example")));
            // Nothing can be pressed anywhere, so nothing is lost with the flight.
            Assert.True(file.Keep(Press(2)));
            file.End(At(2));
            file.Again();
            Assert.Equal((PressNote.CantRead, text), (file.Note, File.ReadAllText(At_)));
        }
        Assert.Equal([At_], Directory.GetFiles(_folder.Path));
    }

    /// <summary>A2a-R7: a locked file allows nothing and stays byte for byte. What came meanwhile is done once it opens.</summary>
    [Fact]
    public void A_locked_file_allows_nothing_and_is_read_again()
    {
        Assert.True(New().Add(Press(1)));
        Assert.True(New().Add(Press(2, "other.example")));
        var bytes = File.ReadAllBytes(At_);
        var file = New();
        using (new FileStream(At_, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal(PressNote.CantOpen, file.Note);
            Assert.False(file.Add(Press(3, "third.example")));
            Assert.False(file.Keep(Press(4, "fourth.example")));
            Assert.False(file.Keep(Press(5)));
            file.End(At(2));
            file.Again();
            Assert.Equal(PressNote.CantOpen, file.Note);
        }
        Assert.Equal(bytes, File.ReadAllBytes(At_));
        file.Again();
        foreach (var held in new[] { file, New() })
            Assert.Equal((PressNote.Read, Press(1), null, Press(4, "fourth.example")), (held.Note, held.Of("airline.example"), held.Of("other.example"), held.Of("fourth.example")));
        Assert.True(file.Add(Press(6, "other.example")));
    }

    /// <summary>A2b-R5: the pilot's word takes one press out, for good. One that can't be written out stays and holds its site back.</summary>
    [Fact]
    public void A_forgotten_press_is_gone_only_once_that_is_written()
    {
        var file = New();
        Assert.True(file.Add(Press(1)) && file.Add(Press(2, "other.example")));
        File.SetAttributes(At_, FileAttributes.ReadOnly);
        try
        {
            Assert.False(file.Forget(At(1)));
            Assert.Equal((Press(1), false), (file.Of("airline.example"), file.Add(Press(3))));
        }
        finally { File.SetAttributes(At_, FileAttributes.Normal); }
        Assert.Equal(Press(1), New().Of("airline.example"));
        Assert.True(file.Forget(At(1)));
        foreach (var held in new[] { file, New() }) Assert.Equal((null, Press(2, "other.example")), (held.Of("airline.example"), held.Of("other.example")));
        Assert.True(file.Forget(At(1)));
        Assert.True(file.Add(Press(3)));
    }

    /// <summary>A2b.11: a word that could not be written is only of that flight. The file keeps the press and holds the site back once it opens.</summary>
    [Fact]
    public void A_locked_file_keeps_a_press_the_pilot_ended()
    {
        Assert.True(New().Add(Press(1)));
        var file = New();
        using (new FileStream(At_, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(file.Keep(Press(4, "fourth.example")));
            Assert.True(file.Forget(At(1)) && file.Forget(At(4)));
            Assert.False(file.SetAside());
            Assert.False(file.Add(Press(2, "other.example")));
        }
        file.Again();
        foreach (var held in new[] { file, New() }) Assert.Equal((Press(1), null), (held.Of("airline.example"), held.Of("fourth.example")));
    }

    /// <summary>A2b.11: a file that says nothing is kept under another name, and a new one begins. One that can be read is never set aside.</summary>
    [Theory]
    [MemberData(nameof(Broken))]
    public void A_file_that_says_nothing_is_set_aside_once(string text)
    {
        File.WriteAllText(At_, text);
        var file = New();
        using (new FileStream(At_, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.False(file.SetAside());
            Assert.Equal((PressNote.CantRead, false), (file.Note, file.Add(Press(1))));
        }
        Assert.True(file.SetAside());
        Assert.False(file.SetAside());
        Assert.Equal((text, "[]"), (File.ReadAllText(Path.Combine(_folder.Path, "booking-presses.unreadable.json")), File.ReadAllText(At_)));
        Assert.Equal(PressNote.Read, New().Note);
        Assert.True(file.Add(Press(1)));
        Assert.DoesNotContain(_log, l => l.Contains("example") || l.Contains("XEX") || l.Contains('\\') || l.Contains("booking-presses"));
    }

    /// <summary>A2a-R8: the log is told that something went wrong and nothing of what is in the file.</summary>
    [Fact]
    public void The_log_holds_no_site_route_time_or_path()
    {
        A_press_that_can_t_be_written_is_none();
        File.WriteAllText(At_, """[{"plugin":"vamsys","host":"airline.example","from":"XEXA","to":"XEXB"}]""");
        Assert.Equal(PressNote.CantRead, New().Note);
        using (new FileStream(At_, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Assert.Equal(PressNote.CantOpen, New().Note);
        Assert.True(_log.Count >= 3);
        Assert.DoesNotContain(_log, l => l.Contains("example") || l.Contains("XEX") || l.Contains("2026") || l.Contains('\\') || l.Contains(BookingPressFile.FileName));
        Assert.DoesNotContain("XEXA", $"{Press(1)}");
    }
}
