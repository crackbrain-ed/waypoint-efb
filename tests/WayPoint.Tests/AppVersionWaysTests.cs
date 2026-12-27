using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using WayPoint.Core.Apps;

namespace WayPoint.Tests;

/// <summary>The table of the ways: data that ships with wayPoint, held here to what the reading and the page rely on.</summary>
public sealed class AppVersionWaysTests
{
    private static readonly AppVersionWays Ways = WayPoint.App.Services.AppVersionWays;

    /// <summary>A table with one invented app: what is given stands in place of its reading, and beside the rest.</summary>
    internal static string Table(string read = "\"read\": \"fileVersion\"", string page = "https://example.org/app") => $$$"""
        {"hosts": ["example.org"], "apps": [{"id": "example-app", {{{read}}}, "page": {{{JsonSerializer.Serialize(page)}}},
          "installed": {"pattern": "[0-9]\\.[0-9]", "parts": [1, 2]}, "listed": {"pattern": "[0-9]", "parts": [1]}}]}
        """;

    [Fact]
    public void Each_app_of_the_table_is_a_known_one_and_has_one_way()
    {
        Assert.Equal(["vpilot", "any2gsx", "activeSky", "simtoolkitpro", "fsuipc7", "fsltl"], Ways.All.Select(w => w.Id));
        Assert.All(Ways.All, w => Assert.NotNull(WayPoint.App.Services.KnownApps.Find(w.Id)));
        Assert.Equal([AppVersionRead.ProductVersion, AppVersionRead.OwnFile, AppVersionRead.FileVersion, AppVersionRead.FileVersion,
            AppVersionRead.UninstallEntry, AppVersionRead.FileVersion], Ways.All.Select(w => w.Read));
        Assert.Null(Ways.Find("example-app"));
        Assert.Empty(AppVersionWays.None.All);
    }

    /// <summary>
    /// The table and its patterns are made at the first comparison, not at every start. The program is loaded a second time, on its
    /// own: in this one another test may have asked for the table already.
    /// </summary>
    [Fact]
    public void Making_the_services_makes_no_table()
    {
        using var folder = new TempFolder();
        var program = new AssemblyLoadContext("a fresh start").LoadFromAssemblyPath(typeof(WayPoint.App.Services).Assembly.Location);
        var services = program.GetType(typeof(WayPoint.App.Services).FullName!)!;
        Assert.NotSame(typeof(WayPoint.App.Services), services);
        var parse = program.GetType(typeof(WayPoint.App.AppOptions).FullName!)!.GetMethod(nameof(WayPoint.App.AppOptions.Parse))!;
        var build = services.GetMethod(nameof(WayPoint.App.Services.Build))!;
        var made = (Lazy<AppVersionWays>)services.GetField("VersionWays", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

        Action<string> log = _ => { };
        var options = parse.Invoke(null, [new[] { "--sim", "real", "--data", folder.Path }, null]);
        Assert.NotNull(build.Invoke(null, [options, null, log, .. build.GetParameters().Skip(3).Select(p => p.DefaultValue)]));
        Assert.False(made.IsValueCreated);
        Assert.NotEmpty(((AppVersionWays)services.GetProperty(nameof(WayPoint.App.Services.AppVersionWays))!.GetValue(null)!).All);
        Assert.True(made.IsValueCreated);
    }

    [Fact]
    public void A_way_names_its_file_only_where_one_is_read_and_as_a_plain_name()
    {
        Assert.All(Ways.All, w =>
        {
            Assert.Equal(w.Read is AppVersionRead.OwnFile, w.File is not null && w.Field is not null);
            Assert.InRange(w.Above, 0, w.Read is AppVersionRead.OwnFile ? 1 : 0);
            foreach (var name in new[] { w.File, w.Field }.OfType<string>()) Assert.Matches(@"^[A-Za-z0-9_-]+(\.json)?\z", name);
        });
        Assert.Equal(("version.json", "Version", 1), (Ways.Find("any2gsx")!.File, Ways.Find("any2gsx")!.Field, Ways.Find("any2gsx")!.Above));
    }

    [Fact]
    public void Only_what_a_maker_says_itself_is_told_of_its_app()
    {
        Assert.Equal(["activeSky", "any2gsx"], Ways.All.Where(w => w.SaysItself is AppSaysItself.ShowsIt).Select(w => w.Id).Order(StringComparer.Ordinal));
        Assert.Equal("fsuipc7", Assert.Single(Ways.All, w => w.SaysItself is AppSaysItself.AsksAtStart).Id);
    }

    /// <summary>Risk K2-R3, on the table itself: the address as it is written, and as wayPoint has read it.</summary>
    [Fact]
    public void Every_makers_page_is_a_page_on_a_reviewed_host()
    {
        using var table = JsonDocument.Parse(WayPoint.Plugins.BuiltIn.AppVersionWays);
        var hosts = table.RootElement.GetProperty("hosts").EnumerateArray().Select(h => h.GetString()!).ToList();
        Assert.All(table.RootElement.GetProperty("apps").EnumerateArray(), app =>
        {
            var page = app.GetProperty("page").GetString()!;
            var at = new Uri(page);
            Assert.StartsWith("https://", page);
            Assert.True(at is { Scheme: "https", IsDefaultPort: true, UserInfo: "" });
            Assert.Contains(at.Host, hosts);
            Assert.DoesNotMatch(@"(?i)\.(exe|msi|zip)$", at.AbsolutePath);
            Assert.Equal(at, Ways.Find(app.GetProperty("id").GetString()!)!.Page);
        });
        // No host is left over from an app that went.
        Assert.Equal(hosts.Order(StringComparer.Ordinal), Ways.All.Select(w => w.Page!.Host).Distinct().Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("http://example.org/app")]
    [InlineData("https://example.org:8443/app")]
    [InlineData("https://someone@example.org/app")]
    [InlineData("https://example.org@example.com/app")]
    [InlineData("https://example.com/app")]
    [InlineData("https://sub.example.org/app")]
    [InlineData("https://example.org/app/setup.exe")]
    [InlineData("https://example.org/app/setup.MSI")]
    [InlineData("https://example.org/app/setup.zip?from=page#top")]
    [InlineData("https://example.org/app/setup%2Eexe")]
    [InlineData("https://example.org/app/setup.exe/")]
    [InlineData("file:///C:/app")]
    [InlineData("/app")]
    [InlineData("")]
    public void An_address_that_is_no_reviewed_page_is_no_page(string page)
    {
        Assert.NotNull(Assert.Single(AppVersionWays.Read(Table()).All).Page);
        Assert.Null(Assert.Single(AppVersionWays.Read(Table(page: page)).All).Page);
    }

    [Theory]
    [InlineData("\"read\": \"somewhere\"")]
    [InlineData("\"read\": 1")]
    [InlineData("\"read\": \"fileVersion\", \"cutAtPluss\": true")]
    [InlineData("\"page\": \"https://example.org/\"")]
    public void A_slip_in_the_table_is_not_passed_over(string read) => Assert.Throws<JsonException>(() => AppVersionWays.Read(Table(read)));

    [Fact]
    public void A_pattern_that_counts_no_part_is_refused()
    {
        Assert.Throws<JsonException>(() => new VersionPattern("[0-9]", []));
        Assert.Throws<JsonException>(() => new VersionPattern("[0-9]", [0]));
    }
}
