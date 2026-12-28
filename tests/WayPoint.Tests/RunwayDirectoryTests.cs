using System.IO.Compression;
using System.Text;
using WayPoint.Core.Airports;

namespace WayPoint.Tests;

public sealed class RunwayDirectoryTests
{
    // Invented runways in the generator's own format.
    private const string First = "XEXA\t8000\t150\tASP\t06\t10\t20\t66.5\t300\t24\t10.0087\t20.0204\t246.5\t";
    private const string Second = "XEXA\t\t\t\t18L\t10.01\t20.01\t\t\t36R\t9.99\t20.01\t\t";

    private static string Text(params string[] rows) =>
        $"# wayPoint runways from OurAirports (ourairports.com/data), Public Domain. Source date 2026-01-01. {rows.Length} runways.\n# fields\n{string.Join('\n', rows)}\n";

    private static byte[] Pack(string text)
    {
        var buffer = new MemoryStream();
        using (var gz = new GZipStream(buffer, CompressionLevel.Fastest, leaveOpen: true)) gz.Write(Encoding.UTF8.GetBytes(text));
        return buffer.ToArray();
    }

    internal static RunwayDirectory Read(params string[] rows) => new(() => new MemoryStream(Pack(Text(rows))));

    /// <summary>No runway, no exception and one line in the log, however often it is asked.</summary>
    private static string Refused(byte[] file)
    {
        var log = new List<string>();
        var runways = new RunwayDirectory(() => new MemoryStream(file), log.Add);
        Assert.Empty(runways.Ends("XEXA"));
        Assert.Empty(runways.Ends("XEXA"));
        Assert.Equal(0, runways.Count);
        Assert.Equal("", runways.Source);
        return Assert.Single(log);
    }

    [Fact]
    public void An_airport_gives_both_ends_of_each_runway_with_every_field()
    {
        var runways = Read(First, Second);
        Assert.Equal(2, runways.Count);
        Assert.Contains("Source date 2026-01-01", runways.Source);
        var ends = runways.Ends(" xexa ");
        Assert.Equal(["06", "24", "18L", "36R"], ends.Select(e => e.Name));
        Assert.Equal(new RunwayEnd("XEXA", "06", 10, 20, 10.0087, 20.0204, 66.5, 300, 8000, 150, "ASP"), ends[0]);
        Assert.Equal(new RunwayEnd("XEXA", "24", 10.0087, 20.0204, 10, 20, 246.5, null, 8000, 150, "ASP"), ends[1]);
        Assert.Equal(new RunwayEnd("XEXA", "18L", 10.01, 20.01, 9.99, 20.01, null, null, null, null, null), ends[2]);
        Assert.Empty(runways.Ends("XEXB"));
        Assert.Empty(runways.Ends(null));
    }

    [Fact]
    public void The_file_is_read_once_and_only_when_an_airport_is_asked_for()
    {
        var opened = 0;
        var runways = new RunwayDirectory(() => { opened++; return new MemoryStream(Pack(Text(First))); });
        Assert.False(runways.WasRead);
        Assert.Equal(0, opened);
        Parallel.For(0, 20, _ => Assert.Equal(2, runways.Ends("XEXA").Count));
        Assert.True(runways.WasRead);
        Assert.Equal(1, opened);
    }

    [Fact]
    public void A_build_without_the_file_knows_no_runway_and_says_so_once()
    {
        var log = new List<string>();
        var runways = new RunwayDirectory(() => null, log.Add);
        Assert.Empty(runways.Ends("XEXA"));
        Assert.Empty(runways.Ends("XEXA"));
        Assert.Contains("not in this build", Assert.Single(log));
        Assert.Empty(RunwayDirectory.Empty.Ends("XEXA"));
    }

    [Fact]
    public void A_cut_file_gives_no_runways()
    {
        // Rows that don't pack to nothing, so that a cut takes some of them away.
        var packed = Pack(Text([.. Enumerable.Range(0, 3000).Select(i => First.Replace("20.0204", $"20.0{i * 7919 % 9000 + 1000}"))]));
        foreach (var part in new[] { 0.1, 0.5, 0.9, 0.99 }) Refused(packed[..(int)(packed.Length * part)]);
        Refused(packed[..5]);
        Refused([]);
        Refused(Encoding.UTF8.GetBytes(Text(First)));
        // Whole as a gzip, but its end was lost before it was packed.
        Assert.Contains("as many runways", Refused(Pack(Text(First, Second).Replace(Second, ""))));
        Assert.Contains("as many runways", Refused(Pack(First)));
        // A digit of another script in the first line is no number.
        Assert.Contains("as many runways", Refused(Pack(Text(First).Replace(" 1 runways", " \u0661 runways"))));
    }

    [Fact]
    public void A_line_of_1_MB_gives_no_runways() =>
        Assert.Contains("a line is too long", Refused(Pack(Text(First, new string('X', 1024 * 1024)))));

    [Fact]
    public void A_file_over_the_limit_gives_no_runways_and_is_not_unpacked_whole()
    {
        Assert.Contains("too many lines", Refused(Pack(Text([.. Enumerable.Repeat("X", RunwayDirectory.MaxLines)]))));

        // 256 MB of nothing, packed to a few hundred KB.
        var bomb = new MemoryStream();
        using (var gz = new GZipStream(bomb, CompressionLevel.Fastest, leaveOpen: true))
        {
            var part = new byte[1024 * 1024];
            for (var i = 0; i < 256; i++) gz.Write(part);
        }
        var file = bomb.ToArray();
        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Contains("too large", Refused(file));
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 8L * RunwayDirectory.MaxBytes);
    }

    [Theory]
    [InlineData(5, "90.1")]
    [InlineData(5, "-90.1")]
    [InlineData(5, "")]
    [InlineData(5, "NaN")]
    [InlineData(6, "181")]
    [InlineData(10, "")]
    [InlineData(1, "499")]
    [InlineData(1, "25001")]
    [InlineData(1, "Infinity")]
    [InlineData(2, "-5")]
    [InlineData(7, "361")]
    [InlineData(8, "-1")]
    [InlineData(0, "XX1")]
    [InlineData(4, "<b>")]
    [InlineData(4, "6")]
    [InlineData(4, "37")]
    [InlineData(4, "06X")]
    [InlineData(9, "24<b>")]
    [InlineData(3, "<b>")]
    public void A_runway_with_a_wrong_value_is_refused_and_the_others_stay(int field, string value)
    {
        var f = First.Split('\t');
        f[field] = value;
        var runways = Read(string.Join('\t', f), Second);
        Assert.Equal(["18L", "36R"], runways.Ends("XEXA").Select(e => e.Name));
        Assert.Equal(1, runways.Count);
    }

    [Fact]
    public void A_runway_with_both_ends_in_the_same_place_is_refused()
    {
        Assert.Empty(Read(First.Replace("10.0087\t20.0204", "10\t20")).Ends("XEXA"));
        Assert.Empty(Read(First.Replace("10.0087\t20.0204", "10.0001\t20.0001")).Ends("XEXA"));
    }

    /// <summary>Until runways.tsv.gz is made, the build has none, and then nothing is known. Once it is there, it is whole.</summary>
    [Fact]
    public void The_shipped_file_is_whole_when_it_is_in_the_build()
    {
        var log = new List<string>();
        var runways = RunwayDirectory.Shipped(log.Add);
        using var file = typeof(RunwayDirectory).Assembly.GetManifestResourceStream(RunwayDirectory.Resource);
        if (file is null)
        {
            Assert.Empty(runways.Ends("LBSF"));
            Assert.Single(log);
            return;
        }
        Assert.True(file.Length < 1_000_000);
        Assert.True(runways.Count > 5_000);
        Assert.Contains("OurAirports", runways.Source);
        Assert.Contains("Public Domain", runways.Source);
        Assert.NotEmpty(runways.Ends("LBSF"));
        Assert.Empty(log);
    }
}
