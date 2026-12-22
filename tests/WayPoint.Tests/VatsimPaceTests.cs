using WayPoint.Core.Network;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class VatsimPaceTests
{
    private readonly NetworkPace _pace = new();

    private bool Round(double at, bool refused = false)
    {
        if (!_pace.StartRound(At(at))) return false;
        _pace.RoundDone(At(at), refused);
        return true;
    }

    [Fact]
    public void A_round_waits_15_seconds_and_a_filing_read_30()
    {
        Assert.True(Round(0));
        Assert.False(Round(14.9));
        Assert.True(Round(15));

        Assert.True(_pace.StartFilings(At(15)));
        _pace.FilingsDone(At(15), false);
        Assert.False(_pace.StartFilings(At(44.9)));
        Assert.True(_pace.StartFilings(At(45)));
    }

    [Fact]
    public void A_round_given_up_neither_blocks_the_next_nor_ends_a_wait()
    {
        Assert.True(_pace.StartRound(At(0)));
        _pace.RoundGivenUp();
        Assert.True(_pace.StartRound(At(15)));
        _pace.RoundDone(At(15), refused: true);
        _pace.RoundGivenUp();
        // After the wait, a second refusal still doubles it: the round given up ended nothing.
        Assert.True(_pace.StartFilings(At(75)));
        _pace.FilingsGivenUp();
        Assert.True(Round(75, refused: true));
        Assert.False(Round(194.9));
        Assert.True(Round(195));
    }

    [Fact]
    public void No_second_read_of_a_kind_starts_while_one_runs()
    {
        Assert.True(_pace.StartRound(At(0)));
        Assert.False(_pace.StartRound(At(100)));
        // The other kind has its own.
        Assert.True(_pace.StartFilings(At(100)));
        Assert.False(_pace.StartFilings(At(200)));
    }

    [Fact]
    public void A_refusal_stops_both_kinds_for_a_minute_and_doubles_to_five()
    {
        Assert.True(Round(0, refused: true));
        Assert.False(_pace.StartFilings(At(59.9)));
        Assert.False(Round(59.9));
        Assert.True(Round(60, refused: true));
        Assert.False(Round(179.9));
        Assert.True(Round(180, refused: true));
        Assert.False(Round(419.9));
        Assert.True(Round(420, refused: true));
        Assert.False(Round(719.9));
        Assert.True(Round(720, refused: true));
        Assert.False(Round(1019.9));
        Assert.True(Round(1020));
        // Answered again: the next refusal starts at a minute.
        Assert.True(Round(1035, refused: true));
        Assert.True(Round(1095));
    }

    [Fact]
    public void A_history_read_waits_30_seconds_and_its_refusal_holds_the_feed_back()
    {
        Assert.True(_pace.StartHistory(At(0)));
        Assert.False(_pace.StartHistory(At(100)));
        _pace.HistoryGivenUp();
        Assert.False(_pace.StartHistory(At(29.9)));
        Assert.True(_pace.StartHistory(At(30)));
        _pace.HistoryDone(At(40), refused: true);

        Assert.False(_pace.StartRound(At(99)));
        Assert.False(_pace.StartHistory(At(99)));
        Assert.True(_pace.StartRound(At(100)));
    }
}
