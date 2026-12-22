using WayPoint.Core.Network;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>A history source a test writes by hand.</summary>
internal sealed class HandHistory : INetworkHistorySource
{
    public List<HistoryEntry> Entries { get; } = [];
    public List<HistoryFiling> Filings { get; } = [];
    public double? Hours { get; set; } = 230;
    public bool Count { get; set; } = true;
    /// <summary>The most rows a page holds, whatever is asked.</summary>
    public int Cap { get; set; } = 1000;
    public int PageChars { get; set; } = 100;
    /// <summary>By "filings", "stats" or "history:{offset}".</summary>
    public Dictionary<string, NoAnswerReason> Fails { get; } = [];
    public WayPoint.Core.Outside.OutsideHold? Held { get; init; }
    public Func<int, IReadOnlyList<HistoryEntry>>? PageOf { get; set; }
    public string? Hangs { get; set; }
    public List<string> Asked { get; } = [];

    private async Task<NetworkRead<T>> Serve<T>(string what, Func<T> value, CancellationToken ct) where T : class
    {
        lock (Asked) Asked.Add(what);
        if (Hangs == what) await Task.Delay(Timeout.Infinite, ct);
        ct.ThrowIfCancellationRequested();
        return Fails.TryGetValue(what, out var why) ? new NetworkRead<T>.NoAnswer(why, Held) : new NetworkRead<T>.Got(value(), T0);
    }

    public Task<NetworkRead<HistoryFilings>> ReadHistoryFilingsAsync(MemberId id, CancellationToken ct) =>
        Serve("filings", () => new HistoryFilings(Filings.ToList(), 10), ct);

    public Task<NetworkRead<MemberStats>> ReadStatsAsync(MemberId id, CancellationToken ct) =>
        Serve("stats", () => new MemberStats(Hours, 10), ct);

    public Task<NetworkRead<HistoryPage>> ReadHistoryAsync(MemberId id, int offset, int limit, CancellationToken ct) => Serve("history:" + offset, () =>
    {
        var page = PageOf?.Invoke(offset) ?? Entries.Skip(offset).Take(Math.Min(limit, Cap)).ToList();
        return new HistoryPage(page, page.Count, Count ? Entries.Count : null, PageChars);
    }, ct);

    /// <summary>One hour online, a day apart, numbered from 1.</summary>
    public static HistoryEntry Entry(int n, string callsign = "XAMPLE1") =>
        new(n.ToString(), callsign, T0.AddDays(-n), T0.AddDays(-n).AddHours(1), callsign.Contains('_'));

    public HandHistory With(int count)
    {
        Entries.AddRange(Enumerable.Range(1, count).Select(n => Entry(n)));
        return this;
    }
}

public sealed class HistoryReaderTests
{
    private static readonly MemberId Id = new("9000001");
    private static readonly HistoryLimits Quick = new() { Pause = TimeSpan.Zero, PageSize = 2 };
    private readonly HandHistory _source = new();
    private readonly ManualClock _clock = new();

    private Task<HistoryRead> Read(HistoryLimits? limits = null, params string[] stored) =>
        new HistoryReader(_source, _clock, limits ?? Quick).ReadAsync(Id, stored.ToHashSet(), (_, _) => { }, CancellationToken.None);

    [Fact]
    public void The_limits_are_the_stated_ones() => Assert.Equal(
        (100, TimeSpan.FromSeconds(2), 50, 2 * 1024 * 1024, 16 * 1024 * 1024, TimeSpan.FromMinutes(10)),
        (new HistoryLimits().PageSize, new HistoryLimits().Pause, new HistoryLimits().NewPages, new HistoryLimits().AnswerSize,
            new HistoryLimits().WholeSize, new HistoryLimits().Whole));

    [Theory]
    [InlineData(1000, true)]
    [InlineData(1, true)]
    [InlineData(1000, false)]
    public async Task The_whole_history_is_read_over_several_pages(int cap, bool count)
    {
        _source.With(5);
        (_source.Cap, _source.Count) = (cap, count);
        var progress = new List<int>();

        var read = await new HistoryReader(_source, _clock, Quick).ReadAsync(Id, new HashSet<string>(), (rows, _) => progress.Add(rows), CancellationToken.None);

        Assert.Equal((5, 5, (int?)(count ? 5 : null), (double?)230, true, (HistoryStop?)null),
            (read.Sessions.Count, read.Rows, read.Total, read.PilotHours, read.FilingsTold, read.Stop));
        Assert.Equal(["filings", "stats", "history:0"], _source.Asked.Take(3));
        Assert.Equal(5, progress[^1]);
    }

    [Fact]
    public async Task Every_request_but_the_first_waits()
    {
        _source.With(3);
        var reading = Read(new() { PageSize = 2 });
        for (var asked = 1; asked < 4; asked++)
        {
            await Eventually(() => _clock.Delays.Count(d => d == TimeSpan.FromSeconds(2)) == asked);
            Assert.Equal(asked, _source.Asked.Count);
            _clock.Advance(TimeSpan.FromSeconds(1.9));
            Assert.Equal(asked, _source.Asked.Count);
            _clock.Advance(TimeSpan.FromSeconds(0.1));
        }
        Assert.Equal(3, (await reading).Sessions.Count);
        Assert.Equal(["filings", "stats", "history:0", "history:2"], _source.Asked);
    }

    private static async Task Eventually(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
    }

    [Theory]
    [InlineData("filings", 1, 0)]
    [InlineData("stats", 2, 0)]
    [InlineData("history:2", 4, 2)]
    public async Task A_refusal_anywhere_ends_the_read(string where, int requests, int sessions)
    {
        _source.With(6).Fails[where] = NoAnswerReason.Refused;

        var read = await Read();

        Assert.Equal((HistoryStop.Refused, requests, sessions), (read.Stop, _source.Asked.Count, read.Sessions.Count));
    }

    [Theory]
    [InlineData(NoAnswerReason.Timeout, HistoryStop.NoAnswer)]
    [InlineData(NoAnswerReason.BadAnswer, HistoryStop.Unreadable)]
    [InlineData(NoAnswerReason.Unreachable, HistoryStop.Unreachable)]
    public async Task A_page_without_an_answer_keeps_what_came(NoAnswerReason why, HistoryStop stop)
    {
        _source.With(6).Fails["history:2"] = why;

        var read = await Read();

        Assert.Equal((stop, 2, 4), (read.Stop, read.Sessions.Count, _source.Asked.Count));
    }

    [Fact]
    public async Task Filings_and_stats_without_an_answer_do_not_stop_it()
    {
        _source.With(1).Fails["filings"] = NoAnswerReason.Timeout;
        _source.Fails["stats"] = NoAnswerReason.BadAnswer;

        var read = await Read();

        Assert.Equal((false, (double?)null, 1, (HistoryStop?)null), (read.FilingsTold, read.PilotHours, read.Sessions.Count, read.Stop));
    }

    [Fact]
    public async Task The_page_cap_counts_only_pages_that_bring_something_new()
    {
        _source.With(10);
        var limits = Quick with { NewPages = 2 };

        var first = await Read(limits);
        var second = await Read(limits, first.Sessions.Select(s => s.Key).ToArray());

        Assert.Equal((HistoryStop.Pages, 4), (first.Stop, first.Sessions.Count));
        // The two stored pages are passed, and stay in the result.
        Assert.Equal((HistoryStop.Pages, 8), (second.Stop, second.Sessions.Count));
    }

    [Fact]
    public async Task All_answers_together_are_capped()
    {
        _source.With(10).PageChars = 1000;

        var read = await Read(Quick with { WholeSize = 2000 });

        Assert.Equal((HistoryStop.Size, 4), (read.Stop, read.Sessions.Count));
    }

    [Fact]
    public async Task The_whole_read_is_capped_in_time()
    {
        _source.With(6).Hangs = "history:2";

        var reading = Read();
        await Eventually(() => _source.Asked.Contains("history:2"));
        _clock.Advance(TimeSpan.FromMinutes(10));
        var read = await reading;

        Assert.Equal((HistoryStop.Time, 2), (read.Stop, read.Sessions.Count));
    }

    [Fact]
    public async Task A_cancelled_read_throws()
    {
        _source.With(2).Hangs = "history:0";
        using var stop = new CancellationTokenSource();

        var reading = new HistoryReader(_source, _clock, Quick).ReadAsync(Id, new HashSet<string>(), (_, _) => { }, stop.Token);
        await Eventually(() => _source.Asked.Contains("history:0"));
        stop.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);
    }

    [Fact]
    public async Task A_server_that_ignores_the_offset_is_stopped()
    {
        _source.With(6).PageOf = _ => _source.Entries.Take(2).ToList();

        var read = await Read();

        Assert.Equal((HistoryStop.Unreadable, 2, 4), (read.Stop, read.Sessions.Count, _source.Asked.Count));
    }

    [Fact]
    public async Task An_empty_page_before_the_count_is_unreadable()
    {
        _source.With(6).PageOf = offset => offset == 0 ? _source.Entries.Take(2).ToList() : [];

        Assert.Equal(HistoryStop.Unreadable, (await Read()).Stop);
    }

    [Fact]
    public async Task What_is_no_finished_pilot_session_is_counted_and_left_out()
    {
        _source.Entries.AddRange(
        [
            HandHistory.Entry(1), HandHistory.Entry(1),
            HandHistory.Entry(2, "XEXA_TWR"),
            new("3", "XAMPLE1", T0, null),
            new("4", "XAMPLE1", null, T0),
            new("5", "XAMPLE1", T0, T0),
            new(null, "XAMPLE1", T0, T0.AddHours(1)), new(null, "XAMPLE1", T0, T0.AddHours(1)),
        ]);

        var read = await Read(Quick with { PageSize = 100 });

        Assert.Equal((2, 1, 1, 2), (read.Sessions.Count, read.Controllers, read.Unfinished, read.Unreadable));
        Assert.Equal(["1", $"{T0:O}|XAMPLE1"], read.Sessions.Select(s => s.Key));
    }

    private static HistoryFiling Filing(string? connection, string from, string to, double minutesAfterStart, string callsign = "XAMPLE1") =>
        new(connection, callsign, from, to, T0.AddDays(-1).AddMinutes(minutesAfterStart));

    private async Task<(string?, string?)> Route(params HistoryFiling[] filings)
    {
        _source.Entries.Add(HandHistory.Entry(1));
        _source.Filings.AddRange(filings);
        var session = (await Read()).Sessions.Single(s => s.Key == "1");
        return (session.From, session.To);
    }

    [Fact]
    public async Task A_route_is_the_newest_filing_of_the_connection_before_its_end() => Assert.Equal(("XEXA", "XEXC"), await Route(
        Filing("1", "XEXA", "XEXB", -10), Filing("1", " xexa", "XEXC ", 10), Filing("1", "XEXB", "XEXA", 90)));

    [Theory]
    [InlineData(null)]
    [InlineData("0")]
    [InlineData("")]
    public async Task A_filing_without_a_connection_is_taken_by_callsign_and_time(string? connection) =>
        Assert.Equal(("XEXA", "XEXB"), await Route(Filing(connection, "XEXA", "XEXB", -119), Filing(connection, "XEXA", "XEXB", 5)));

    [Theory]
    [InlineData("XAMPLE1", -121)]
    [InlineData("XAMPLE1", 61)]
    [InlineData("XAMPLE2", 0)]
    public async Task A_filing_out_of_time_or_of_another_callsign_gives_none(string callsign, double at) =>
        Assert.Equal((null, null), await Route(Filing(null, "XEXA", "XEXB", at, callsign)));

    [Fact]
    public async Task Two_routes_that_fit_give_none() =>
        Assert.Equal((null, null), await Route(Filing(null, "XEXA", "XEXB", 1), Filing(null, "XEXA", "XEXC", 2)));

    [Fact]
    public async Task A_filing_that_fits_two_sessions_gives_neither_a_route()
    {
        _source.Entries.AddRange([new("a", "XAMPLE1", T0, T0.AddHours(1)), new("b", "XAMPLE1", T0.AddHours(1), T0.AddHours(2))]);
        _source.Filings.Add(new(null, "XAMPLE1", "XEXA", "XEXB", T0));

        Assert.All((await Read()).Sessions, s => Assert.Equal((null, null), (s.From, s.To)));
    }

    [Fact]
    public async Task No_route_is_made_of_ZZZZ_or_of_text() =>
        Assert.Equal((null, null), await Route(Filing("1", "ZZZZ", "somewhere", 0)));
}
