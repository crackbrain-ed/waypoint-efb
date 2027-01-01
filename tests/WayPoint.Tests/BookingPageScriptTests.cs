using System.Text.Json;
using WayPoint.Core.Booking;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests;

public sealed class BookingPageScriptTests
{
    private static readonly BookingLook Blank =
        new(true, 1, "/p", false, false, false, [], 0, false, null, null, null, 0, null, null, null, [], null, false, false, 0, []);

    private static string Json(BookingLook look) => JsonSerializer.Serialize(look, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    [Fact]
    public void A_wrong_shape_is_nothing()
    {
        Assert.NotNull(VamsysPages.BookingOf(Json(Blank)));
        foreach (var bad in new[] { "null", "[]", "{}", Json(Blank).Replace("\"ready\":true", "\"ready\":1"), Json(Blank).Replace("\"matches\":0", "\"matches\":-1") })
            Assert.Null(VamsysPages.BookingOf(bad));
    }

    [Fact]
    public void Texts_are_cut_cleaned_and_the_harmless_message_dropped()
    {
        var look = VamsysPages.BookingOf(Json(Blank with
        {
            Aircraft = "A\u0007​" + new string('x', 100),
            Messages = ["No alternate selected", new string('y', 300), "b", "c"],
        }))!;
        Assert.Equal((60, 'A', 'x'), (look.Aircraft!.Length, look.Aircraft[0], look.Aircraft[1]));
        Assert.Equal([200, 1], look.Messages.Select(m => m.Length));
    }

    [Theory]
    [InlineData("""{"said":true,"listed":true,"unread":3}""", true, true, 3)]
    [InlineData("""{"said":false,"listed":true,"unread":null}""", false, true, null)]
    [InlineData("""{"said":true,"listed":false,"unread":0}""", true, false, null)]
    [InlineData("""{"said":true,"listed":false,"unread":"3"}""", true, false, null)]
    [InlineData("""{"said":true,"listed":false,"unread":1000001}""", true, false, null)]
    [InlineData("""{"said":false,"listed":false,"unread":3}""", null, null, null)]
    [InlineData("null", null, null, null)]
    [InlineData("[]", null, null, null)]
    public void Notices_are_told_the_same_by_every_reader_and_a_number_only_when_it_is_one(string told, bool? said, bool? listed, int? unread)
    {
        var expected = said is { } s ? new MustRead(s, listed!.Value, unread) : null;
        string With(string json) => json[..^1] + ",\"notices\":" + told + "}";
        var list = JsonSerializer.Serialize(new { ready = true, origin = 1, path = "/p", signIn = false, robot = false, listRead = false, more = false, pageSize = false, mark = "", rows = Array.Empty<object>(),
            from = (string?)null, passengers = (string?)null, level = (string?)null, alternate = (string?)null, aircraft = Array.Empty<string>() });
        var box = JsonSerializer.Serialize(JumpseatLook.Checking(new("https://airline.example/p")), JsonSerializerOptions.Web).Replace(",\"notices\":null", "");
        var events = """{"ready":true,"path":"/p","signIn":false,"robot":false,"cards":[],"more":false,"mark":"","lines":[]}""";
        var booking = Json(Blank).Replace(",\"notices\":null", "");
        Assert.Equal([expected, expected, expected, expected],
            new[] { VamsysPages.List(With(list))!.Notices, VamsysPages.BookingOf(With(booking))!.Notices, VamsysPages.JumpseatOf(With(box))!.Notices, VamsysPages.EventsOf(With(events))!.Notices });
        // An answer without the field is read as before.
        Assert.Equal([null, null, null, null], new[] { VamsysPages.List(list)!.Notices, VamsysPages.BookingOf(booking)!.Notices, VamsysPages.JumpseatOf(box)!.Notices, VamsysPages.EventsOf(events)!.Notices });
    }

    [Fact]
    public void Acts_carry_the_document_and_path_and_only_true_is_done()
    {
        var values = new BookingValues("XEXA", "XEXB", "X-EXMP", null, Support.At(0), "VATSIM");
        using var act = JsonDocument.Parse(BookingCommand.Act("network", values, Blank, "VATSIM"));
        Assert.Equal(("network", 1d, "/p"), (act.RootElement.GetProperty("do").GetString(), act.RootElement.GetProperty("origin").GetDouble(),
            act.RootElement.GetProperty("path").GetString()));
        Assert.True(PageSaid.Done("""{"done":true}"""));
        Assert.NotEqual(true, PageSaid.Done("""{"done":"yes"}"""));
        Assert.NotEqual(true, PageSaid.Done("nope"));
        // Every click goes through the one helper that knows what is never pressed.
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(VamsysPages.Booking, @"\.click\(\)"));
        Assert.DoesNotContain("document.cookie", VamsysPages.Booking);
    }

    [Fact]
    public void The_booking_still_never_presses_a_jumpseat()
    {
        Assert.Contains(@"NEVER = /cancel|rebook|jumpseat|pirep|claim|\b(un)?star\b|\bregister\b/i", VamsysPages.Booking);
        // Another script does, and neither window runs the other's.
        Assert.DoesNotContain("Submit", VamsysPages.Booking);
        Assert.DoesNotContain("Create Booking", VamsysPages.Jumpseat);
    }

    [Fact]
    public void The_robot_sign_is_read_and_a_missing_one_is_refused()
    {
        Assert.True(VamsysPages.BookingOf(Json(Blank with { Robot = true }))!.Robot);
        Assert.Null(VamsysPages.BookingOf(Json(Blank).Replace(",\"robot\":false", "")));
        using var look = JsonDocument.Parse(BookingCommand.LookOnly);
        Assert.Equal(("look", ""), (look.RootElement.GetProperty("do").GetString(), look.RootElement.GetProperty("reg").GetString()));
    }
}
