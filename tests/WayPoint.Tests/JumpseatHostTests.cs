using System.Text.Json;

namespace WayPoint.Tests;

/// <summary>The program, the real hidden window and the invented box: the whole way of a jumpseat.</summary>
[Collection(WebView2Tests.Jumpseat)]
public sealed class JumpseatWholeWayTests
{
    [RuntimeTheory]
    [InlineData("elsewhere", "done", 1)]
    [InlineData("jumpseat-no-from", "done", 1)]
    [InlineData("jumpseat-slow", "done", 1)]
    [InlineData("jumpseat-loading", "done", 1)]
    [InlineData("jumpseat-refused", "refused", 1)]
    [InlineData("jumpseat-none", "notOffered", 0)]
    [InlineData("jumpseat-two", "several", 0)]
    [InlineData("jumpseat-charge", "unknownPage", 0)]
    [InlineData("jumpseat-submits", "unknownPage", 0)]
    [InlineData("jumpseat-booked", "bookingOpen", 0)]
    [InlineData("jumpseat-no-button", "noButton", 0)]
    [InlineData("jumpseat-there", "alreadyThere", 0)]
    [InlineData("jumpseat-airline", "otherAirline", 0)]
    public async Task It_ends_as_it_should_and_presses_only_what_it_may(string mode, string at, int submits)
    {
        using var ui = new UiThread();
        var folder = new TempFolder(browser: true);
        try
        {
            await using var host = await Host.Start(new PumpedSource(), folder: folder, post: ui.Post, quick: true, bookPage: mode, booksForMe: true);
            async Task<JsonElement> Until(string path, Func<JsonElement, bool> done)
            {
                for (var until = DateTime.UtcNow.AddSeconds(90); ; await Task.Delay(100))
                {
                    var state = JsonDocument.Parse(await host.Http.GetStringAsync(path)).RootElement;
                    if (done(state)) return state;
                    Assert.True(DateTime.UtcNow < until, $"{(state.TryGetProperty("jumpseat", out var j) ? j : state)}\n{string.Join('\n', host.Log)}\n{string.Join(',', host.FakeBooking.Presses)}");
                }
            }
            await host.SetUp();
            await host.Setup("airline", new { value = "airline.example" });
            await host.Post("/api/airline/read", new { again = false });
            await Until("/api/airline/lists", l => l.GetProperty("at").GetString() == "ready" && l.GetProperty("from").GetString() == "XEXC");
            await host.Post("/api/airline/jumpseat", new { icao = "XEXA" });
            var state = await Until("/api/state", s => s.TryGetProperty("jumpseat", out var j) && j.GetProperty("at").GetString() == at);
            Assert.Equal(submits, host.FakeBooking.Jumpseats);
            var pressed = host.FakeBooking.Presses;
            if (submits == 1) Assert.Equal(["Jumpseat", "Select an option", "Submit"], pressed);
            else Assert.DoesNotContain("Submit", pressed);
            Assert.All(pressed, p => Assert.Contains(p, (string[])["Jumpseat", "Select an option", "Submit"]));
            // The mouse goes down on the wanted airport and on nothing else. The list takes it there and is drawn anew, before the click.
            Assert.Equal(submits == 1 || mode == "jumpseat-submits" ? ["XEXA / XEA - Example Field"] : [], host.FakeBooking.Downs);
            if (at == "done") Assert.Equal("XEXA", state.GetProperty("airlineAirport").GetProperty("icao").GetString());
            if (at == "refused") Assert.Equal("You can <b>not</b> jumpseat to XEXA now.", state.GetProperty("jumpseat").GetProperty("says").GetString());
        }
        finally { folder.Dispose(); }
    }
}
