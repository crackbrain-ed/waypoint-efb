using System.Text.Json;
using WayPoint.Core.Booking;

namespace WayPoint.Tests;

public sealed class BookingPageScriptTests
{
    private static readonly BookingLook Blank =
        new(true, 1, "/p", false, false, false, [], 0, false, null, null, null, 0, null, null, null, [], null, false, false, 0, []);

    private static string Json(BookingLook look) => JsonSerializer.Serialize(look, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    [Fact]
    public void A_wrong_shape_is_nothing()
    {
        Assert.NotNull(BookingPageScript.Parse(Json(Blank)));
        foreach (var bad in new[] { "null", "[]", "{}", Json(Blank).Replace("\"ready\":true", "\"ready\":1"), Json(Blank).Replace("\"matches\":0", "\"matches\":-1") })
            Assert.Null(BookingPageScript.Parse(bad));
    }

    [Fact]
    public void Texts_are_cut_cleaned_and_the_harmless_message_dropped()
    {
        var look = BookingPageScript.Parse(Json(Blank with
        {
            Aircraft = "A\u0007​" + new string('x', 100),
            Messages = ["No alternate selected", new string('y', 300), "b", "c"],
        }))!;
        Assert.Equal((60, 'A', 'x'), (look.Aircraft!.Length, look.Aircraft[0], look.Aircraft[1]));
        Assert.Equal([200, 1], look.Messages.Select(m => m.Length));
    }

    [Fact]
    public void Acts_carry_the_document_and_path_and_only_true_is_done()
    {
        var values = new BookingValues("XEXA", "XEXB", "X-EXMP", null, Support.At(0), true);
        using var act = JsonDocument.Parse(BookingPageScript.Act("network", values, Blank, "VATSIM"));
        Assert.Equal(("network", 1d, "/p"), (act.RootElement.GetProperty("do").GetString(), act.RootElement.GetProperty("origin").GetDouble(),
            act.RootElement.GetProperty("path").GetString()));
        Assert.True(BookingPageScript.Done("""{"done":true}"""));
        Assert.False(BookingPageScript.Done("""{"done":"yes"}"""));
        Assert.False(BookingPageScript.Done("nope"));
        // Every click goes through the one helper that knows what is never pressed.
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(BookingPageScript.Source, @"\.click\(\)"));
        Assert.DoesNotContain("document.cookie", BookingPageScript.Source);
    }

    [Fact]
    public void The_booking_still_never_presses_a_jumpseat()
    {
        Assert.Contains(@"NEVER = /cancel|rebook|jumpseat|pirep|claim|\b(un)?star\b|\bregister\b/i", BookingPageScript.Source);
        // Another script does, and neither window runs the other's.
        Assert.DoesNotContain("Submit", BookingPageScript.Source);
        Assert.DoesNotContain("Create Booking", JumpseatPageScript.Source);
    }

    [Fact]
    public void The_robot_sign_is_read_and_a_missing_one_is_refused()
    {
        Assert.True(BookingPageScript.Parse(Json(Blank with { Robot = true }))!.Robot);
        Assert.Null(BookingPageScript.Parse(Json(Blank).Replace(",\"robot\":false", "")));
        using var look = JsonDocument.Parse(BookingPageScript.LookOnly);
        Assert.Equal(("look", ""), (look.RootElement.GetProperty("do").GetString(), look.RootElement.GetProperty("reg").GetString()));
    }
}
