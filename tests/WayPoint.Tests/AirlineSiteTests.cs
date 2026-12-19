using WayPoint.Core.Setup;

namespace WayPoint.Tests;

public sealed class AirlineSiteTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    [Theory]
    [InlineData("va.example.com", "https://va.example.com")]
    [InlineData(" https://VA.Example.com/crew?x=1#top ", "https://va.example.com/crew")]
    public void A_typed_address_is_kept_as_host_and_path(string typed, string kept) =>
        Assert.Equal(kept, AirlineSite.Parse(typed)!.Address);

    [Theory]
    [InlineData("")]
    [InlineData("http://va.example.com")]
    [InlineData("ftp://va.example.com")]
    [InlineData("https://user:pw@va.example.com")]
    [InlineData("https://va.example.com:8443")]
    [InlineData("https://1.2.3.4.5")]
    [InlineData("https://site.1")]
    [InlineData("1.2.3.999")]
    [InlineData("https://site.0x1f")]
    [InlineData("https://127.0.0.1")]
    [InlineData("https://[::1]")]
    [InlineData("localhost")]
    [InlineData("intranet")]
    [InlineData("va.example.com/\u0007")]
    public void Unsafe_or_odd_addresses_are_refused(string typed) => Assert.Null(AirlineSite.Parse(typed));

    [Fact]
    public void Overlong_addresses_are_refused() => Assert.Null(AirlineSite.Parse("va.example.com/" + new string('a', 300)));

    [Theory]
    [InlineData("https://va.example.com/booking/1", true)]
    [InlineData("https://VA.example.com/", true)]
    [InlineData("https://sub.va.example.com/", false)]
    [InlineData("https://va.example.com.evil.test/", false)]
    [InlineData("http://va.example.com/", false)]
    [InlineData("https://va.example.com:444/", false)]
    [InlineData("https://u@va.example.com/", false)]
    public void Only_the_saved_host_is_covered(string address, bool covered) =>
        Assert.Equal(covered, AirlineSite.Parse("va.example.com")!.Covers(new Uri(address)));

    [Fact]
    public void The_masked_form_does_not_name_the_host() => Assert.DoesNotContain("example", $"{AirlineSite.Parse("va.example.com")}");

    [Fact]
    public void The_site_is_saved_and_an_unparsable_one_reads_as_none()
    {
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        Assert.True(store.Save(SetupSettings.Empty with { Airline = AirlineSite.Parse("va.example.com") }));
        Assert.Equal("https://va.example.com", store.Load()!.Airline!.Address);
        File.WriteAllText(Path.Combine(_folder.Path, "settings.json"),
            "{\"stored\":true,\"scenarios\":[],\"tools\":{},\"airline\":{\"address\":\"http://bad\"}}");
        var read = store.Load()!;
        Assert.Null(read.Airline);
        Assert.False(File.Exists(Path.Combine(_folder.Path, "settings.unreadable.json")));
    }

    [Fact]
    public void The_vamsys_scenarios_have_a_plan_and_pegasus()
    {
        Assert.All(new[] { Tools.VamsysVatsim, Tools.VamsysOffline }, s => Assert.True(Tools.HasPlan(s) && Tools.Airline(s)));
        Assert.True(Tools.Online(Tools.VamsysVatsim));
        Assert.False(Tools.Online(Tools.VamsysOffline));
        Assert.False(Tools.Airline(Tools.SimBriefVatsim));
        Assert.Equal("pegasus", Tools.Id(ToolId.Pegasus));
        Assert.Equal(ToolId.Pegasus, Tools.Parse("pegasus"));
        var all = SetupSettings.Empty with { SimBrief = new(SimBriefIdKind.Username, "x"), Tools = Tools.Programs.ToDictionary(Tools.Id, _ => true) };
        Assert.Equal(ToolId.Pegasus, Tools.Flow(Tools.VamsysOffline, all).Last());
        Assert.DoesNotContain(ToolId.VPilot, Tools.Flow(Tools.VamsysOffline, all));
    }

    [Fact]
    public void Airline_scenarios_are_offered() =>
        Assert.Contains(Tools.Scenarios, s => Tools.Airline(s));

    [Theory]
    [InlineData("a.example.com/", 285)]
    [InlineData("a.example.com/é", 150)]
    public void A_parsed_address_always_parses_to_itself(string host, int pad)
    {
        for (var n = pad - 20; n < pad + 40; n++)
            if (AirlineSite.Parse(host + new string('é', n)) is { } site)
                Assert.Equal(site, AirlineSite.Parse(site.Address));
    }

    [Fact]
    public void The_vamsys_choice_page_is_kept_with_its_path()
    {
        var site = AirlineSite.Parse("https://vamsys.io/select")!;
        Assert.Equal("https://vamsys.io/select", site.Address);
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        Assert.True(store.Save(SetupSettings.Empty with { Airline = site }));
        Assert.Equal(site, store.Load()!.Airline);
        Assert.True(WayPoint.App.ShellUrlOpener.Allowed(site.Uri, site));
    }
}
