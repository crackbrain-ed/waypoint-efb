using System.Diagnostics;
using WayPoint.Core.Apps;
using WayPoint.Core.Updates;

namespace WayPoint.Tests;

/// <summary>The traps of comparing two versions, with the texts real installations gave. A wrong "newer" is the one answer that must not come.</summary>
public sealed class VersionCompareTests
{
    private static readonly DateOnly Today = new(2026, 12, 26);
    private static readonly AppVersionWays Ways = WayPoint.App.Services.AppVersionWays;

    /// <summary>An app of no maker, for the traps of apps the table does not hold.</summary>
    private static readonly AppVersionWay Plain = new("example-app", AppVersionRead.FileVersion, Numbers(), Numbers(), null);

    private static VersionPattern Numbers() => new(@"[0-9]{1,9}(\.[0-9]{1,9}){1,3}", [1, 2, 3, 4]);

    private static AppVersionWay Way(string id) => Ways.Find(id)!;

    /// <summary>The list of today with one app: its versions, each with the days since it was first seen, newest last.</summary>
    private static AppVersionList List(AppVersionWay way, params (string Version, int DaysAgo)[] seen) =>
        new(Today, new Dictionary<string, ListedApp> { [way.Id] = new(seen[^1].Version, seen.Select(s => new SeenVersion(s.Version, Today.AddDays(-s.DaysAgo))).ToList()) });

    private static VersionVerdict Judge(AppVersionWay way, string? installed, params (string Version, int DaysAgo)[] seen) =>
        VersionCompare.Judge(way, installed, List(way, seen), Today);

    private static void Newer(string newest, VersionVerdict said) => Assert.Equal(new VersionVerdict(VersionAnswer.Newer, newest), said);

    [Fact]
    public void Trap_1_numbers_are_compared_as_numbers_and_not_as_text() => Newer("1.20.1", Judge(Plain, "1.8.1", ("1.20.1", 10)));

    [Fact]
    public void Trap_2_a_beta_mark_is_no_older_version() => Assert.Equal(VersionVerdict.CantTell, Judge(Plain, "2.0.19-12", ("2.0.19", 10)));

    /// <summary>An app whose running program counts otherwise than its package. The app is not in the table: its numbers alone stand here.</summary>
    [Fact]
    public void Trap_3_the_number_of_another_count_is_not_taken_for_the_version()
    {
        Assert.Equal(VersionVerdict.Same, Judge(Plain, "4.1.3", ("4.1.3", 10)));
        Assert.Equal(VersionVerdict.CantTell, Judge(Plain, "5.0.0.7414", ("4.1.3", 10)));
        Assert.Null(Ways.Find("gsx"));
    }

    [Fact]
    public void Trap_4_one_number_of_the_file_is_the_listed_one()
    {
        var way = Way("activeSky");
        Assert.Equal(VersionVerdict.CantTell, Judge(way, "1.0.9824.4011", ("9720", 10)));
        Assert.Equal(VersionVerdict.Same, Judge(way, "1.0.9720.20096", ("9720", 10)));
        Newer("9720", Judge(way, "1.0.9700.1", ("9720", 10)));
        // The number alone is no version of its program, nor is the program's a listed one.
        Assert.Equal(VersionVerdict.CantTell, Judge(way, "9700", ("9720", 10)));
        Assert.Equal(VersionVerdict.CantTell, Judge(way, "1.0.9700.1", ("1.0.9720.20096", 10)));
    }

    /// <summary>What a pilot sees beside the listed number: the part that was compared, and the whole number wherever its front counts.</summary>
    [Theory]
    [InlineData("activeSky", "1.0.9700.1", "9700")]
    [InlineData("activeSky", "2.0.19-12", "2.0.19-12")]
    [InlineData("activeSky", "9700", "9700")]
    [InlineData("activeSky", null, null)]
    [InlineData("vpilot", "3.12.1+0a1b2c", "3.12.1")]
    [InlineData("fsuipc7", "v7.5.10", "7.5.10")]
    [InlineData("simtoolkitpro", "1.1.0.0", "1.1.0.0")]
    public void The_installed_version_is_shown_as_the_part_that_is_compared(string id, string? installed, string? shown) =>
        Assert.Equal(shown, VersionCompare.Shown(Way(id), installed));

    [Fact]
    public void Only_a_way_whose_parts_are_not_the_front_shows_a_part()
    {
        Assert.Null(new VersionPattern(@"[0-9.]+", [1, 2]).Counted("1.2.3"));
        Assert.Equal("2.03", new VersionPattern(@"[0-9.]+", [2, 3]).Counted("1.2.03"));
        Assert.Equal("2", new VersionPattern(@"[0-9.]+", [2, 3]).Counted("1.2"));
        Assert.Null(new VersionPattern(@"[0-9.]+", [2, 3]).Counted("1.2.x"));
    }

    [Fact]
    public void Trap_5_a_declared_prefix_is_taken_off()
    {
        Assert.Equal(VersionVerdict.Same, Judge(Way("fsuipc7"), "v7.5.10", ("7.5.10", 10)));
        Newer("7.5.10", Judge(Way("fsuipc7"), "v7.5.9", ("7.5.10", 10)));
        Assert.Equal(VersionVerdict.CantTell, Judge(Way("fsuipc7"), "vv7.5.9", ("7.5.10", 10)));
        Assert.Equal(VersionVerdict.CantTell, Judge(Plain, "v7.5.9", ("7.5.10", 10)));
    }

    [Fact]
    public void Trap_6_a_prefix_that_is_not_declared_stays() => Assert.Equal(VersionVerdict.CantTell, Judge(Plain, "opentrack-2026.1.0", ("2026.2.0", 10)));

    [Fact]
    public void Trap_7_a_count_that_began_again_says_nothing() => Assert.Equal(VersionVerdict.CantTell, Judge(Plain, "1.11.0", ("1.0.1", 10)));

    [Fact]
    public void Trap_8_a_name_is_no_version() => Assert.Equal(VersionVerdict.CantTell, Judge(Plain, "FSDreamTeam Updater", ("4.1.3", 10)));

    [Fact]
    public void Trap_9_a_missing_part_is_nought()
    {
        Assert.Equal(VersionVerdict.Same, Judge(Way("vpilot"), "3.12.1", ("3.12.1.0", 10)));
        Assert.Equal(VersionVerdict.Same, Judge(Way("fsltl"), "1.3.6.0", ("1.3.6", 10)));
        Newer("3.12.1.1", Judge(Way("vpilot"), "3.12.1", ("3.12.1.1", 10)));
    }

    /// <summary>The registry said 0.1.220 and the file 1.0.54. A way has one kind of reading, so the other text can't stand in for it.</summary>
    [Fact]
    public void Trap_10_one_place_is_read_and_nothing_stands_in_for_it()
    {
        Assert.Equal(typeof(AppVersionRead), typeof(AppVersionWay).GetProperty(nameof(AppVersionWay.Read))!.PropertyType);
        Newer("1.0.54", Judge(Plain, "0.1.220", ("1.0.54", 10)));
        Assert.Equal(VersionVerdict.Same, Judge(Plain, "1.0.54", ("1.0.54", 10)));
        Assert.Equal(VersionVerdict.CantTell, Judge(Plain, null, ("1.0.54", 10)));
        Assert.Throws<System.Text.Json.JsonException>(() => AppVersionWays.Read(AppVersionWaysTests.Table("""
            "read": ["fileVersion", "uninstallEntry"]
            """)));
    }

    [Fact]
    public void Trap_11_a_version_waits_a_day_and_the_newest_is_named()
    {
        Assert.Equal(1, AppVersions.WaitDays);
        Assert.Equal(VersionVerdict.CantTell, Judge(Plain, "1.0", ("1.1", 0)));
        Newer("1.1", Judge(Plain, "1.0", ("1.1", 1)));
        Newer("1.2", Judge(Plain, "1.0", ("1.1", 5), ("1.2", 0)));
        // The one that waited long enough is the pilot's own.
        Assert.Equal(VersionVerdict.CantTell, Judge(Plain, "1.1", ("1.1", 5), ("1.2", 0)));
    }

    [Fact]
    public void Trap_12_a_part_of_forty_digits_is_no_number()
    {
        var digits = new string('9', 40);
        Assert.Equal(VersionVerdict.CantTell, Judge(Plain, $"1.{digits}", ("2.0", 10)));
        Assert.Equal(VersionVerdict.CantTell, Judge(Plain, "1.0", ($"1.{digits}", 10)));
        // Also where a pattern would let it through.
        var wide = Plain with { Installed = new("[0-9.]+", [1, 2]), Listed = new("[0-9.]+", [1, 2]) };
        Assert.Equal(VersionVerdict.CantTell, Judge(wide, $"1.{digits}", ("2.0", 10)));
        Assert.Equal(VersionVerdict.CantTell, Judge(wide, "1.0", ($"1.{digits}", 10)));
    }

    /// <summary>The program here says "3.12.1", with no mark. The mark is the one another program of this kind carries.</summary>
    [Fact]
    public void Trap_13_a_build_mark_is_cut_only_where_it_is_declared()
    {
        const string marked = "3.12.1+eeb96";
        Assert.Equal(VersionVerdict.Same, Judge(Way("vpilot"), "3.12.1", ("3.12.1", 10)));
        Assert.Equal(VersionVerdict.Same, Judge(Way("vpilot"), marked, ("3.12.1", 10)));
        Newer("3.12.2", Judge(Way("vpilot"), marked, ("3.12.2", 10)));
        Assert.Equal(VersionVerdict.CantTell, Judge(Way("vpilot"), "3.12.1-beta+eeb96", ("3.12.2", 10)));
        Assert.All(Ways.All.Where(w => w.Id != "vpilot"), w => Assert.False(w.CutAtPlus));
        Assert.Equal(VersionVerdict.CantTell, Judge(Way("fsltl"), marked, ("3.12.2", 10)));
    }

    [Fact]
    public void Trap_14_an_app_with_a_version_every_day_is_told_from_the_second_day_on()
    {
        for (var day = 0; day <= 10; day++)
        {
            var seen = Enumerable.Range(0, day + 1).Select(i => ($"1.{i + 1}", day - i)).ToArray();
            if (day == 0) Assert.Equal(VersionVerdict.CantTell, Judge(Plain, "1.0", seen));
            else Newer(seen[^1].Item1, Judge(Plain, "1.0", seen));
        }
    }

    [Fact]
    public void Trap_15_a_version_the_pilot_left_out_is_not_told_again_and_the_next_one_waits_too()
    {
        VersionVerdict LeftOut(string? version, int next) =>
            VersionCompare.Judge(Plain, "1.1", List(Plain, ("1.2", 10), ("1.3", next)), Today, version);
        Assert.Equal(VersionVerdict.CantTell, LeftOut("1.2", 0));
        Newer("1.3", LeftOut("1.2", 1));
        Newer("1.3", LeftOut(null, 0));
        Assert.Equal(VersionVerdict.CantTell, LeftOut("1.3", 1));
    }

    [Fact]
    public void Trap_16_a_day_still_to_come_does_not_count()
    {
        Assert.Equal(VersionVerdict.CantTell, Judge(Plain, "1.0", ("1.1", -1)));
        var last = new AppVersionList(DateOnly.MaxValue, new Dictionary<string, ListedApp> { [Plain.Id] = new("1.1", [new("1.1", DateOnly.MaxValue)]) });
        foreach (var today in new[] { DateOnly.MinValue, Today, DateOnly.MaxValue })
            Assert.Equal(VersionVerdict.CantTell, VersionCompare.Judge(Plain, "1.0", last, today));
    }

    [Fact]
    public void Without_a_way_a_list_the_app_or_a_fresh_list_nothing_is_told()
    {
        var list = List(Plain, ("1.1", 20));
        Newer("1.1", VersionCompare.Judge(Plain, "1.0", list, Today));
        Assert.Equal(VersionVerdict.CantTell, VersionCompare.Judge(null, "1.0", list, Today));
        Assert.Equal(VersionVerdict.CantTell, VersionCompare.Judge(Plain, "1.0", null, Today));
        Assert.Equal(VersionVerdict.CantTell, VersionCompare.Judge(Plain with { Id = "another" }, "1.0", list, Today));
        Newer("1.1", VersionCompare.Judge(Plain, "1.0", list, Today.AddDays(14)));
        Assert.Equal(VersionVerdict.CantTell, VersionCompare.Judge(Plain, "1.0", list, Today.AddDays(15)));
        Assert.Equal(VersionVerdict.CantTell, VersionCompare.Judge(Plain, "1.1", list, Today.AddDays(15)));
    }

    [Fact]
    public void A_version_above_the_newest_was_taken_back_and_does_not_count() =>
        Assert.Equal(VersionVerdict.CantTell, Judge(Plain, "1.0", ("1.3", 10), ("1.1", 0)));

    [Fact]
    public void Nothing_but_noughts_is_no_version()
    {
        Assert.Equal(VersionVerdict.CantTell, Judge(Plain, "0.0.0.0", ("1.1", 10)));
        Assert.Equal(VersionVerdict.CantTell, Judge(Way("activeSky"), "1.0.0000.1", ("9720", 10)));
        Assert.Equal(VersionVerdict.CantTell, Judge(Plain, "0.0.0", ("0.0", 10)));
    }

    /// <summary>Risk K2-R1, for every app of the table: with a real version it can say "newer", with any other text it can't.</summary>
    [Fact]
    public void A_text_that_does_not_fit_says_nothing_for_every_app()
    {
        Assert.NotEmpty(Ways.All);
        Assert.All(Ways.All, way =>
        {
            var (own, high) = way.Id == "activeSky" ? ("1.0.9700.1", "99999") : ("1.2.3", "9999.0.0");
            Newer(high, Judge(way, own, (high, 10)));
            foreach (var text in new[]
            {
                null, "", " ", ".", "1", "1.", ".1", "1..2", "1.2.3.4.5", own + "-12", own + "beta", own + " RC1", own + "_RC4", own + "a", own + " ", " " + own, own + "\n",
                own + ".", "-" + own, own.Replace('.', ','), "FSDreamTeam Updater", "opentrack-2026.1.0", "\u0661.\u0662.\u0663",
            })
            {
                Assert.Equal(VersionVerdict.CantTell, Judge(way, text, (high, 10)));
                if (text is not null) Assert.Equal(VersionVerdict.CantTell, Judge(way, own, (text, 10)));
            }
            if (!way.CutAtPlus) Assert.Equal(VersionVerdict.CantTell, Judge(way, own + "+build1", (high, 10)));
            Assert.Equal(VersionVerdict.CantTell, Judge(way, own, (high + "+build1", 10)));
        });
    }

    /// <summary>Risk K2-R2.</summary>
    [Fact]
    public void A_crafted_text_neither_throws_nor_takes_long()
    {
        string[] crafted =
        [
            "", new('1', 1_000_000), string.Concat(Enumerable.Repeat("1.", 500_000)), string.Concat(Enumerable.Repeat("1.", 60)) + "x", new('.', 100), new('+', 100_000),
            new('v', 100_000), "1.0\0", "\uD800.1", "1\u202E.0", "\uFF11.\uFF10", "1.0\u200B", "\u0967.\u0966", "2147483648.4294967296", "1e9.0", "0x1.0",
        ];
        foreach (var way in Ways.All.Append(Plain))
        {
            var good = way.Id == "activeSky" ? ("1.0.9700.1", "9720") : ("1.0.1", "1.1.1");
            foreach (var text in crafted)
            {
                // The quickest of a few: another program may hold one up, the text would hold up all.
                var least = Enumerable.Range(0, 5).Min(_ =>
                {
                    var watch = Stopwatch.StartNew();
                    Assert.Equal(VersionVerdict.CantTell, Judge(way, text, (good.Item2, 10)));
                    Assert.Equal(VersionVerdict.CantTell, Judge(way, good.Item1, (text, 10)));
                    Assert.Equal(VersionVerdict.CantTell, Judge(way, good.Item1, (text, 10), (good.Item2, 0)));
                    return watch.Elapsed;
                });
                Assert.True(least < TimeSpan.FromMilliseconds(10), $"{way.Id}: {least.TotalMilliseconds} ms");
            }
        }
    }
}
