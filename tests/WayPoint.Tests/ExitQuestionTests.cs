using WayPoint.App;
using WayPoint.Core.Session;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class ExitQuestionTests
{
    private readonly List<IReadOnlyList<string>> _asked = [];
    private readonly List<string> _log = [];
    private int _exits, _kept;

    private ExitQuestion Question(Func<IReadOnlyList<string>, bool?> answer, params Func<Task<string?>>[] reasons) =>
        new(reasons, lost => { _asked.Add(lost); return answer(lost); }, () => _exits++, _log.Add);

    private static Func<Task<string?>> Says(string? text) => () => Task.FromResult(text);

    [Theory]
    [InlineData(true, 1, 0)]
    [InlineData(false, 0, 1)]
    [InlineData(null, 0, 0)]
    public void Several_reasons_are_one_question_and_its_answer_holds(bool? answer, int exits, int kept)
    {
        Question(_ => answer, Says("One."), Says(null), Says("Two.")).Press(() => _kept++);
        Assert.Equal(["One.", "Two."], Assert.Single(_asked));
        Assert.Equal((exits, kept), (_exits, _kept));
        // Nothing to lose is not asked about.
        Question(_ => false, Says(null)).Press();
        Assert.Equal((1, exits + 1), (_asked.Count, _exits));
    }

    [Fact]
    public void A_second_press_while_it_is_asked_asks_no_second_time()
    {
        ExitQuestion question = null!;
        question = Question(_ => { question.Press(); return false; }, Says("One."));
        question.Press();
        Assert.Single(_asked);
        // Kept open, the next press asks again.
        question.Press();
        Assert.Equal((2, 0), (_asked.Count, _exits));
    }

    [Fact]
    public void A_reason_that_fails_or_a_window_that_does_not_come_holds_nobody_back()
    {
        Question(_ => false, () => throw new InvalidOperationException()).Press();
        Question(_ => throw new InvalidOperationException(), Says("One.")).Press();
        Assert.Equal((2, 2), (_exits, _log.Count));
    }

    [Fact]
    public void It_says_since_when_what_is_lost_and_that_it_is_for_good()
    {
        var now = new DateTimeOffset(2026, 9, 28, 10, 45, 0, TimeSpan.Zero);
        Assert.Equal("Your flight was last saved at 10:42Z, and wayPoint keeps trying to save it. What came after is lost when you exit. That can't be taken back.", ExitQuestion.NotSaved(now.AddMinutes(-3), now));
        Assert.StartsWith("Your flight was last saved at 27 Sep, 23:50Z,", ExitQuestion.NotSaved(now.AddHours(-10).AddMinutes(-55), now));
        Assert.Equal("Your flight is not saved yet, and wayPoint keeps trying to save it. It is lost when you exit. That can't be taken back.", ExitQuestion.NotSaved(null, now));
    }

    [Theory]
    [InlineData(false, true, false, "XAMPLE1", "The report for XAMPLE1 was not seen as sent. wayPoint doesn't send it once you exit.", true)]
    [InlineData(false, true, false, "XAMPLE1", "The report for XAMPLE1 was not seen as sent. Look in Pegasus before you exit.")]
    [InlineData(false, true, true, "XAMPLE1", "The report for XAMPLE1 may already be sent. Look in Pegasus before you exit.")]
    [InlineData(true, true, true, "", "Your report may already be sent. Look in Pegasus before you exit.")]
    [InlineData(true, true, false, "XAMPLE1", "The report for XAMPLE1 waits for your answer. wayPoint asks again when you start it.")]
    [InlineData(true, false, false, "", "How your flight ended waits for your answer. wayPoint asks again when you start it.")]
    public void It_says_what_of_the_end_is_open(bool asks, bool report, bool mayBeSent, string callsign, string says, bool sends = false) =>
        Assert.Equal(says, ExitQuestion.EndOpen(new(asks, report, mayBeSent, sends, callsign, "Pegasus")));
}
