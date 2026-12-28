namespace WayPoint.Tests.Net;

/// <summary>SplitMix64: the same seed gives the same numbers on every PC and every .NET, which System.Random does not promise.</summary>
internal sealed class Seeded(ulong seed)
{
    private ulong _at = seed;

    public ulong Next()
    {
        var z = _at += 0x9E3779B97F4A7C15;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
        return z ^ (z >> 31);
    }

    public int Below(int count) => (int)(Next() % (ulong)count);

    public T[] Shuffled<T>(IEnumerable<T> of)
    {
        var all = of.ToArray();
        for (var i = all.Length - 1; i > 0; i--)
        {
            var j = Below(i + 1);
            (all[i], all[j]) = (all[j], all[i]);
        }
        return all;
    }
}

/// <summary>Start rows in which every allowed pair of two parts' start states stands at least once, and no other pair.</summary>
internal static class Pairs
{
    public const ulong Seed = 117;
    /// <summary>Rows made for each one that is kept: more give fewer rows and take longer.</summary>
    private const int Tries = 12;
    /// <summary>States put into one row before it is given up. A row that can be filled takes about one for each part.</summary>
    private const int Most = 20_000;

    /// <returns>Rows of a state's key for each part, in the table's order.</returns>
    public static IReadOnlyList<IReadOnlyList<string>> Rows(StateTable table, ulong seed = Seed)
    {
        var random = new Seeded(seed);
        var keys = table.Parts.SelectMany(p => p.States.Where(s => s.Start).Select(s => s.Key)).ToArray();
        var part = table.Parts.SelectMany((p, i) => p.States.Where(s => s.Start).Select(_ => i)).ToArray();
        var starts = Enumerable.Range(0, table.Parts.Count).Select(p => Enumerable.Range(0, keys.Length).Where(s => part[s] == p).ToArray()).ToArray();
        var index = keys.Select((k, i) => (k, i)).ToDictionary(x => x.k, x => x.i);
        // An order of the runtime's sets is no order to count on: the pairs are kept in the table's.
        var open = Allowed(table).Select(p => (A: index[p.A], B: index[p.B])).ToList();
        var left = new bool[keys.Length, keys.Length];
        foreach (var (a, b) in open) (left[a, b], left[b, a]) = (true, true);
        var refuses = keys.Select(k => Enumerable.Range(0, keys.Length).Where(o => !table.MayStartWith(k, keys[o])).ToArray()).ToArray();

        List<IReadOnlyList<string>> rows = [];
        while (open.Count > 0)
        {
            var (a, b) = open[random.Below(open.Count)];
            int[] best = [];
            var most = 0;
            for (var i = 0; i < Tries; i++)
            {
                var row = Filled(a, b);
                var gain = Among(row).Count(p => left[p.A, p.B]);
                if (gain > most) (best, most) = (row, gain);
            }
            rows.Add([.. best.Select(s => keys[s])]);
            foreach (var (x, y) in Among(best)) (left[x, y], left[y, x]) = (false, false);
            open.RemoveAll(p => !left[p.A, p.B]);
        }
        return rows;

        static IEnumerable<(int A, int B)> Among(int[] row) => row.SelectMany((a, i) => row.Skip(i + 1).Select(b => (a, b)));

        int[] Filled(int a, int b)
        {
            var row = Enumerable.Repeat(-1, starts.Length).ToArray();
            // How many states of the row refuse each state, and how many states each part has left.
            var refused = new int[keys.Length];
            var fits = starts.Select(s => s.Length).ToArray();
            var steps = 0;
            Put(a, 1);
            Put(b, 1);
            return Fill() ? row : throw new InvalidDataException(
                $"No start row was found for {keys[a]} with {keys[b]}. In {StateTable.Where}, \"never\": refuse that pair too, or allow what a third part needs.");

            void Put(int s, int by)
            {
                row[part[s]] = by > 0 ? s : -1;
                foreach (var o in refuses[s])
                {
                    if (refused[o] == 0) fits[part[o]]--;
                    if ((refused[o] += by) == 0) fits[part[o]]++;
                }
            }

            bool Fill()
            {
                var empty = random.Shuffled(Enumerable.Range(0, row.Length).Where(p => row[p] < 0));
                if (empty.Length == 0) return true;
                // A part with no state left ends the row at once, one with a single state comes first.
                var at = empty.MinBy(p => Math.Min(fits[p], 2));
                foreach (var s in random.Shuffled(starts[at].Where(s => refused[s] == 0)).OrderByDescending(s => row.Count(o => o >= 0 && left[s, o])))
                {
                    if (++steps > Most) return false;
                    Put(s, 1);
                    if (Fill()) return true;
                    Put(s, -1);
                }
                return false;
            }
        }
    }

    /// <summary>Each pair of start states of two parts that no rule refuses, once.</summary>
    public static IEnumerable<(string A, string B)> Allowed(StateTable table) => All(table).Where(p => table.MayStartWith(p.A, p.B));

    public static IEnumerable<(string A, string B)> All(StateTable table) =>
        table.Parts.SelectMany((p, i) => table.Parts.Skip(i + 1).SelectMany(q =>
            p.States.Where(s => s.Start).SelectMany(s => q.States.Where(t => t.Start).Select(t => (s.Key, t.Key)))));

    public static IEnumerable<(string A, string B)> Combinations(IReadOnlyList<string> row) =>
        row.SelectMany((a, i) => row.Skip(i + 1).Select(b => (a, b)));
}
