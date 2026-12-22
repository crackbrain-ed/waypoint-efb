using WayPoint.Core.NetworkClient;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public class AtcMessagesTests
{
    private static AtcSaid Said(string text = "WPT101, hello") => new(MessageKind.Private, "EDDF_APP", null, text);

    [Fact]
    public void Five_rows_at_most_the_newest_first()
    {
        var messages = new AtcMessages();
        for (var i = 1; i <= 7; i++) messages.Add(Said($"text {i}"), At(i));
        Assert.Equal([2, 1], messages.Prune(At(8)));
        Assert.Equal(["text 7", "text 6", "text 5", "text 4", "text 3"], messages.View(false)!.Select(m => m.Text!));
    }

    [Fact]
    public void A_row_goes_by_itself_after_ten_minutes()
    {
        var messages = new AtcMessages();
        messages.Add(Said(), At(0));
        messages.Add(Said(), At(60));
        Assert.Empty(messages.Prune(At(599)));
        Assert.Equal([1], messages.Prune(At(600)));
        Assert.Equal([2], messages.Prune(At(660)));
        Assert.Null(messages.View(false));
    }

    [Fact]
    public void A_critical_phase_holds_a_new_row_and_keeps_one_shown_before()
    {
        var messages = new AtcMessages();
        messages.Add(Said("before"), At(0));
        Assert.Single(messages.View(false)!);
        messages.Add(Said("during"), At(1));
        Assert.Equal(["before"], messages.View(true)!.Select(m => m.Text!));
        Assert.Equal(["during", "before"], messages.View(false)!.Select(m => m.Text!));
    }

    [Theory]
    [InlineData(20805, "120.805")]
    [InlineData(23725, "123.725")]
    [InlineData(18000, "118.000")]
    [InlineData(36975, "136.975")]
    [InlineData(21005, "121.005")]
    [InlineData(17999, null)]
    [InlineData(36976, null)]
    [InlineData(120805, null)]
    [InlineData(0, null)]
    [InlineData(null, null)]
    public void A_frequency_is_written_as_it_is_tuned_or_left_out(int? frequency, string? words) => Assert.Equal(words, AtcMessages.Words(frequency));

    [Fact]
    public void Each_case_has_its_own_words()
    {
        (string, string) Told(MessageKind kind, int? frequency, string? text) =>
            AtcMessages.Told(new AtcMessages().Add(new(kind, "EDDF_APP", frequency, text), At(0)));
        Assert.Equal(("EDDF_APP is calling you", "hello"), Told(MessageKind.Private, null, "hello"));
        Assert.Equal(("EDDF_APP on 120.805", "WPT101 hello"), Told(MessageKind.Radio, 20805, "WPT101 hello"));
        Assert.Equal(("EDDF_APP is calling you", "WPT101 hello"), Told(MessageKind.Radio, 5, "WPT101 hello"));
        Assert.Equal(("SELCAL from EDDF_APP", "On 120.805. Answer on the radio."), Told(MessageKind.Selcal, 20805, null));
        Assert.Equal(("SELCAL from EDDF_APP", "Answer on the radio."), Told(MessageKind.Selcal, null, null));
    }

    [Fact]
    public void A_row_written_out_says_nothing_of_its_text() =>
        Assert.DoesNotContain("hello", $"{new AtcMessages().Add(Said("hello"), At(0))}");
}
