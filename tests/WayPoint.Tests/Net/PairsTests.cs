using System.Text.Json.Nodes;

namespace WayPoint.Tests.Net;

public sealed class PairsTests
{
    private static readonly StateTable Table = StateTable.Read(StateTable.Text());
    private static readonly IReadOnlyList<IReadOnlyList<string>> Rows = Pairs.Rows(Table);

    [Fact]
    public void Every_allowed_pair_of_start_states_stands_in_a_row()
    {
        var made = Rows.SelectMany(Pairs.Combinations).ToHashSet();
        Assert.Equal([], Pairs.Allowed(Table).Where(p => !made.Contains(p)));
        Assert.All(Rows, r => Assert.Equal(Table.Parts.Select(p => p.Id), r.Select(s => s.Split('.')[0])));
        Assert.All(Rows, r => Assert.All(r, k => Assert.True(Table.States.Single(s => s.Key == k).Start)));
    }

    [Fact]
    public void No_row_holds_a_pair_that_can_not_be()
    {
        Assert.Contains(Pairs.All(Table), p => !Table.MayStartWith(p.A, p.B));
        Assert.Equal([], Rows.SelectMany(Pairs.Combinations).Where(p => !Table.MayStartWith(p.A, p.B)));
        // The defaults are what a run starts in when it says nothing.
        Assert.Equal([], Pairs.Combinations([.. Table.Parts.Select(p => $"{p.Id}.{p.Default}")]).Where(p => !Table.MayStartWith(p.A, p.B)));
    }

    [Fact]
    public void A_pair_that_a_third_part_makes_impossible_is_named()
    {
        // A closed tracker has no window, so without a window no end is open: the closed tracker and the open end then fit no row.
        var table = JsonNode.Parse(StateTable.Text())!;
        table["never"]!.AsArray().Add(JsonNode.Parse("""{ "a": ["flight.endOpen"], "b": ["pegasus.noWindow"], "why": "a third part" }"""));
        var said = Assert.Throws<InvalidDataException>(() => Pairs.Rows(StateTable.Read(table.ToJsonString()))).Message;
        Assert.Matches("for progTracker\\.(missing|closed) with flight\\.endOpen", said);
    }

    [Fact]
    public void The_same_seed_gives_the_same_rows()
    {
        Assert.Equal(Rows.SelectMany(r => r), Pairs.Rows(Table).SelectMany(r => r));
        // The numbers of SplitMix64 itself: another generator would give other evenings for the seeds already written down.
        Assert.Equal([0xE220A8397B1DCDAF, 0x6E789E6AA1B965F4], new Seeded(0) is var s ? new[] { s.Next(), s.Next() } : []);
    }
}
