using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Apps;
using WayPoint.Core.Outside;
using WayPoint.Core.Setup;
using WayPoint.Core.Updates;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The project on GitHub of an app the pilot added: what is taken, what is asked and what is kept. A made-up GitHub, through the one limiter.</summary>
public sealed class AppProjectTests : IDisposable
{
    private const string Project = "example-air/example-tool", Asked = "https://api.github.com/repos/example-air/example-tool/releases/latest";
    private const string ToolPath = @"C:\ExampleApps\Example Tool\ExampleTool.exe";
    private static readonly string Tool = AppScan.IdOf(ToolPath);

    private readonly TempFolder _folder = new();
    private readonly ManualClock _clock = new();
    private readonly List<string> _log = [];
    private readonly List<HttpRequestMessage> _asked = [];
    private readonly OutsideCalls _calls;
    private Func<string, HttpResponseMessage> _answer = _ => Tagged("v1.1.0");

    public AppProjectTests() => _calls = new(Path.Combine(_folder.Path, OutsideCalls.FileName), _clock, _log.Add, OutsideLimits.Sites);
    public void Dispose() => _folder.Dispose();

    private sealed class Server(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(answer(request));
    }

    private ProjectReleases Source() => new(new(new OutsideHandler(_calls, _clock, new Server(r => { _asked.Add(r); return _answer(r.RequestUri!.AbsoluteUri); }))), "1.0.16", _log.Add);

    private static HttpResponseMessage Body(string text) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(text)) };
    private static string Release(string tag, string draft = "false", string early = "false") =>
        $$"""{"url":"https://example.org/x","tag_name":{{JsonSerializer.Serialize(tag)}},"draft":{{draft}},"prerelease":{{early}},"assets":[{"browser_download_url":"https://example.org/setup.exe"}],"body":"9.9.9"}""";
    private static HttpResponseMessage Tagged(string tag) => Body(Release(tag));
    private static string? Read(string text) => ProjectReleases.Version(Encoding.UTF8.GetBytes(text));

    /// <summary>The keeper alone: apps by id with what the settings say, all with an installed version.</summary>
    private sealed class Pilot
    {
        public List<(string App, string Text)> Apps { get; } = [("tool", Project)];
        public Dictionary<string, string?> Installed { get; } = new() { ["tool"] = "1.0.0.0" };
        public bool Flight { get; set; }
        public bool On { get; set; } = true;
    }

    private readonly Pilot _pilot = new();

    private AppProjects Projects(IProjectReleases? source = null) => new(source ?? Source(), _folder.Path,
        () => _pilot.Apps.Select(a => (a.App, Project: AppProject.Parse(a.Text))).Where(a => a.Project is not null).Select(a => (a.App, a.Project!)).ToList(),
        () => _pilot.Installed, () => _pilot.Flight, () => _pilot.On, _clock, _log.Add);

    private DateOnly Today => DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);
    private VersionVerdict Judge(AppProjects projects, string app = "tool")
    {
        var known = projects.Of(app)!;
        return VersionCompare.Judge(known.Way, _pilot.Installed.GetValueOrDefault(app), known.List, Today);
    }

    private string Kept => Path.Combine(_folder.Path, AppProjects.FileName);

    // What is taken.

    [Theory]
    [InlineData("example-air/example-tool")]
    [InlineData("  example-air/example-tool ")]
    [InlineData("https://github.com/example-air/example-tool")]
    [InlineData("https://github.com/example-air/example-tool/")]
    [InlineData("https://github.com/example-air/example-tool/releases")]
    [InlineData("https://github.com/example-air/example-tool/releases/tag/v1.2.0")]
    public void A_project_is_its_owner_and_its_name(string typed)
    {
        var project = AppProject.Parse(typed)!;
        Assert.Equal(("example-air", "example-tool", Project), (project.Owner, project.Name, project.Text));
        Assert.Equal((Asked, "https://github.com/example-air/example-tool/releases/latest"), (project.Address.AbsoluteUri, project.Page.AbsoluteUri));
        Assert.DoesNotContain("example", project.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>H1-R1: a typed address makes wayPoint call another host, or a place inside the PC's network.</summary>
    public static TheoryData<string> Refused => new(NoProjects);

    private static readonly string[] NoProjects =
    [
        "github.com.evil.example/a/b", "github.com@evil.example/a/b", "https://github.com.evil.example/a/b", "https://github.com@evil.example/a/b", "https://evil.example/a/b",
        "http://github.com/a/b", "https://api.github.com/a/b", "https://github.com:8443/a/b", "github.com/a/b", "//github.com/a/b", "ftp://github.com/a/b",
        "127.0.0.1", "127.0.0.1/a", "http://127.0.0.1/a/b", "https://127.0.0.1/a/b", "[::1]/a", "192.0.2.10/b", "localhost", "localhost:8080/a", "http://localhost/a/b",
        "a/..", "a/.", "../b", "a/b/../../c", "https://github.com/a/..", "https://github.com/a/b/../../c/d", "https://github.com/a/b/./c", "a/%2e%2e", "https://github.com/a/%2e%2e", "https://github.com/a/b/%2e%2e/c",
        "a\\b", "a/b\\c", "https://github.com\\a\\b", "https://github.com/a/b\\c", "a/b?x=1", "https://github.com/a/b?x=1", "https://github.com/a/b/releases?x=1", "a/b#c", "https://github.com/a/b#c",
        "https://github.com/a", "https://github.com/", "https://github.com//b", "a", "/b", "a/", "a/b/c", "a b/c", "-a/b", "a_b/c", "a.b/c", "a/b\nc", "a/b\u0000", "\u0430/b", "a/<b>",
        new string('a', 40) + "/b", "a/" + new string('b', 101),
    ];

    [Theory]
    [MemberData(nameof(Refused))]
    public void Anything_else_is_refused(string typed) => Assert.Null(AppProject.Parse(typed));

    [Fact]
    public void The_longest_names_are_taken() =>
        Assert.NotNull(AppProject.Parse($"{new string('a', 39)}/{new string('b', 100)}"));

    /// <summary>H1-R1: the only host any request has is the one, and only this one path of it is let out.</summary>
    [Fact]
    public void The_site_is_the_latest_release_of_a_project_and_no_other_address()
    {
        Assert.Equal(OutsideSite.AppProject, OutsideLimits.Of(new Uri(Asked)));
        foreach (var other in new[]
        {
            Asked + "/", Asked + "?x=1", Asked + "#x", Asked.Replace("https", "http"), Asked.Replace(".com/", ".com:8443/"), Asked.Replace("api.github.com", "api.github.com.evil.example"), Asked.Replace("api.", "x@api."),
            "https://api.github.com/", "https://api.github.com/repos/a/b", "https://api.github.com/repos/a/releases/latest", "https://api.github.com/repos/a/b/c/releases/latest", "https://api.github.com/repos/a/b/releases/1",
            "https://api.github.com/repos/a/%2e%2e%2fb/releases/latest", "https://api.github.com/repos//b/releases/latest", "https://api.github.com/user/a/b/releases/latest",
        })
            Assert.Null(OutsideLimits.Of(new Uri(other)));
        Assert.True(OutsideSites.IsOwnHost("api.github.com"));
    }

    // What is read.

    [Fact]
    public async Task One_request_with_the_client_s_name_and_nothing_of_the_pilot()
    {
        Assert.Equal(new(ProjectSaid.Version, "1.1.0"), await Source().ReadAsync(AppProject.Parse(Project)!, default));
        var request = Assert.Single(_asked);
        Assert.Equal((HttpMethod.Get, Asked, "wayPoint/1.0.16"), (request.Method, request.RequestUri!.AbsoluteUri, request.Headers.UserAgent.ToString()));
        Assert.Equal(["Accept", "User-Agent"], request.Headers.Select(h => h.Key).Order());
        Assert.Null(request.Content);
        // Its own turns: wayPoint's own update keeps all of its own.
        Assert.Equal([OutsideSite.AppProject], _calls.Today().Keys);
    }

    [Theory]
    [InlineData("1.2", "1.2")]
    [InlineData("v1.2", "1.2")]
    [InlineData("v1.2.3.4", "1.2.3.4")]
    [InlineData("1", null)]
    [InlineData("1.2.3.4.5", null)]
    [InlineData("V1.2", null)]
    [InlineData("vv1.2", null)]
    [InlineData("latest", null)]
    [InlineData("1.2-beta", null)]
    [InlineData("1.2.0-test", null)]
    [InlineData("1.2rc1", null)]
    [InlineData("1.2 ", null)]
    [InlineData("1.2\n", null)]
    [InlineData("1..2", null)]
    [InlineData("0.0", null)]
    [InlineData("1.99999999999999999999", null)]
    [InlineData("", null)]
    // H1-R3: a tag with markup.
    [InlineData("<b>1.2</b>", null)]
    [InlineData("1.2\"><script>x()</script>", null)]
    public void The_tag_is_the_version_when_it_is_a_number_and_nothing_else(string tag, string? version) => Assert.Equal(version, Read(Release(tag)));

    /// <summary>H1-R3: a hostile answer. A draft and a pre-release are none either.</summary>
    [Fact]
    public void An_answer_that_is_no_finished_release_says_no_version()
    {
        Assert.Equal("1.2", Read(Release("1.2")));
        foreach (var text in new[]
        {
            "", "null", "[]", "{}", "<html></html>", "1.2", Release("1.2")[..^3], Release("1.2") + "x", Release("1.2", draft: "true"), Release("1.2", early: "true"), Release("1.2", draft: "null"), Release("1.2", early: "\"false\""),
            """{"tag_name":"1.2"}""", """{"tag_name":12,"draft":false,"prerelease":false}""", """{"tag_name":"1.2","tag_name":"1.3","draft":false,"prerelease":false}""",
            """{"tag_name":"\ud800","draft":false,"prerelease":false}""", string.Concat(Enumerable.Repeat("{\"a\":", 5000)), Release(new string('1', 10_000)),
        })
            Assert.Null(Read(text));
    }

    /// <summary>A body without an end. It breaks off by itself far behind the limit, so that a slip fails and does not hang.</summary>
    private sealed class Endless : MemoryStream
    {
        public long Given;
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (Given > 5 * ProjectReleases.MaxBytes) return new(0);
            var now = Math.Min(buffer.Length, 4000);
            buffer.Span[..now].Fill((byte)' ');
            Given += now;
            return new(now);
        }
    }

    /// <summary>H1-R3: a large answer.</summary>
    [Fact]
    public async Task Of_an_answer_without_an_end_one_byte_more_than_the_limit_is_read()
    {
        var body = new Endless();
        _answer = _ => new(HttpStatusCode.OK) { Content = new StreamContent(body) };
        Assert.Equal(ProjectSaid.NoVersion, (await Source().ReadAsync(AppProject.Parse(Project)!, default)).Said);
        Assert.Equal(ProjectReleases.MaxBytes + 1, body.Given);
        // One that is whole and too long is refused as well.
        Assert.Null(Read(Release("1.2") + new string(' ', ProjectReleases.MaxBytes)));
    }

    /// <summary>H1-R2: a redirect leads the read elsewhere. The answer behind it would say a newer version.</summary>
    [Theory]
    [InlineData(HttpStatusCode.MovedPermanently, "https://api.github.com/repositories/1/releases/latest")]
    [InlineData(HttpStatusCode.Found, "https://evil.example/repos/example-air/example-tool/releases/latest")]
    [InlineData(HttpStatusCode.Found, "https://api.github.com/repos/other/tool/releases/latest")]
    [InlineData(HttpStatusCode.TemporaryRedirect, "http://127.0.0.1/")]
    [InlineData(HttpStatusCode.PermanentRedirect, Asked)]
    public async Task No_redirect_is_followed(HttpStatusCode status, string to)
    {
        _answer = _ =>
        {
            var answer = Tagged("9.9.9");
            (answer.StatusCode, answer.Headers.Location) = (status, new(to));
            return answer;
        };
        await using var projects = Projects();
        await projects.LookAsync(default);
        Assert.Equal(Asked, Assert.Single(_asked).RequestUri!.AbsoluteUri);
        Assert.Equal((VersionVerdict.CantTell, true), (Judge(projects), projects.Of("tool")!.Unmatched));
    }

    /// <summary>H1-R2: the client of the real wiring follows nothing by itself and keeps no cookie.</summary>
    [Fact]
    public void The_client_follows_nothing_by_itself()
    {
        using var client = ProjectReleases.Client(_calls);
        var handler = (HttpMessageHandler)typeof(HttpMessageInvoker).GetField("_handler", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(client)!;
        while (handler is DelegatingHandler { InnerHandler: { } inner }) handler = inner;
        Assert.True(Assert.IsType<HttpClientHandler>(handler) is { AllowAutoRedirect: false, UseCookies: false });
    }

    // What is asked, and when.

    /// <summary>H1-R6: a second look within 24 hours asks nothing, over a restart and after the project was taken away and named again.</summary>
    [Fact]
    public async Task A_project_is_asked_for_once_in_24_hours()
    {
        await using (var projects = Projects())
        {
            await projects.LookAsync(default);
            _clock.Advance(AppProjects.Every - TimeSpan.FromMinutes(1));
            await projects.LookAsync(default);
            await projects.SavedAsync("tool");
            _pilot.Apps.Clear();
            projects.Tidy();
            Assert.False(File.Exists(Kept));
            _pilot.Apps.Add(("tool", Project.ToUpperInvariant()));
            await projects.SavedAsync("tool");
            Assert.Single(_asked);
        }
        await using var again = Projects();
        await again.LookAsync(default);
        await again.SavedAsync("tool");
        Assert.Single(_asked);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await again.LookAsync(default);
        Assert.Equal(2, _asked.Count);
    }

    /// <summary>H1-R6: one that fails counts like any other, and one that is broken off by the end of wayPoint too.</summary>
    [Fact]
    public async Task A_request_that_fails_is_the_day_s_request()
    {
        _answer = _ => throw new HttpRequestException("example-air");
        await using (var projects = Projects())
        {
            await projects.LookAsync(default);
            // Nothing was said, so nothing is said of it either.
            Assert.False(projects.Of("tool")!.Unmatched);
        }
        _answer = _ => Tagged("1.1.0");
        await using (var again = Projects()) await again.LookAsync(default);
        Assert.Single(_asked);

        _clock.Advance(AppProjects.Every);
        await using (var ending = Projects(new Ending())) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ending.LookAsync(new(true)));
        await using (var ending = Projects(new Ending())) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ending.LookAsync(default));
        await using (var last = Projects()) await last.LookAsync(default);
        Assert.Single(_asked);
    }

    private sealed class Ending : IProjectReleases
    {
        public Task<ProjectAnswer> ReadAsync(AppProject project, CancellationToken ct) => Task.FromException<ProjectAnswer>(new OperationCanceledException());
    }

    private sealed class Counting : IProjectReleases
    {
        public List<string> Asked { get; } = [];
        public ProjectAnswer Says { get; set; } = new(ProjectSaid.Version, "1.1.0");
        public Task<ProjectAnswer> ReadAsync(AppProject project, CancellationToken ct)
        {
            Asked.Add(project.Text);
            return Task.FromResult(Says);
        }
    }

    /// <summary>H1-R6: 11 projects make 10 requests, also when the 11th is saved.</summary>
    [Fact]
    public async Task Eleven_projects_make_ten_requests_and_two_apps_of_one_project_one()
    {
        _pilot.Apps.Clear();
        for (var i = 1; i <= 11; i++)
        {
            _pilot.Apps.Add(($"app{i}", $"example/tool{i}"));
            _pilot.Installed[$"app{i}"] = "1.0";
        }
        _pilot.Apps.Insert(1, ("twin", "Example/Tool1"));
        _pilot.Installed["twin"] = "1.0";
        var source = new Counting();
        await using var projects = Projects(source);
        await projects.LookAsync(default);
        await projects.SavedAsync("app11");
        await projects.LookAsync(default);
        Assert.Equal(Enumerable.Range(1, 10).Select(i => $"example/tool{i}"), source.Asked);
        Assert.NotNull(projects.Of("twin")!.List);
    }

    /// <summary>H1-R6: whatever the pilot names, the site's own count ends it.</summary>
    [Fact]
    public async Task The_site_s_own_count_holds_the_rest_and_what_was_not_sent_is_asked_later()
    {
        await using var projects = Projects();
        for (var i = 1; i <= 13; i++)
        {
            _pilot.Apps[0] = ("tool", $"example/tool{i}");
            await projects.SavedAsync("tool");
            _clock.Advance(TimeSpan.FromSeconds(6));
        }
        Assert.Equal(12, _asked.Count);
        // It is not tried again until the site may be asked: one line in the log, not one a minute.
        var logged = _log.Count;
        for (var i = 0; i < 5; i++)
        {
            _clock.Advance(TimeSpan.FromMinutes(1));
            await projects.LookAsync(default);
        }
        Assert.Equal((12, logged), (_asked.Count, _log.Count));
        _clock.Advance(TimeSpan.FromHours(1));
        await projects.LookAsync(default);
        Assert.Equal(13, _asked.Count);
    }

    /// <summary>H1-R6: a wrong clock. Set back it asks nothing more often, and the project is not left alone for a year either.</summary>
    [Fact]
    public async Task A_clock_that_is_set_back_neither_hammers_nor_stops()
    {
        await using var projects = Projects();
        _clock.Advance(TimeSpan.FromDays(400));
        await projects.LookAsync(default);
        _clock.SetWall(Support.T0);
        for (var i = 0; i < 10; i++) await projects.LookAsync(default);
        Assert.Single(_asked);
        _clock.Advance(AppProjects.Every);
        await projects.LookAsync(default);
        Assert.Equal(2, _asked.Count);
        // The day the tag was first seen lay ahead: it waits from the day the clock was put right.
        Assert.Equal(VersionAnswer.Newer, Judge(projects).Answer);
    }

    [Fact]
    public async Task Nothing_is_asked_during_a_flight_with_the_switch_off_or_without_a_source()
    {
        await using var projects = Projects();
        _pilot.Flight = true;
        await projects.LookAsync(default);
        await projects.SavedAsync("tool");
        (_pilot.Flight, _pilot.On) = (false, false);
        await projects.LookAsync(default);
        await projects.SavedAsync("tool");
        Assert.Empty(_asked);
        // As on the fake sim and the replay: nothing is asked and nothing is written.
        _pilot.On = true;
        await using var none = new AppProjects(null, _folder.Path, () => [("tool", AppProject.Parse(Project)!)], () => _pilot.Installed, () => false, () => true, _clock, _log.Add);
        none.Start();
        await none.LookAsync(default);
        await none.SavedAsync("tool");
        Assert.Empty(_asked);
        Assert.False(File.Exists(Kept));
        await projects.LookAsync(default);
        Assert.Single(_asked);
    }

    [Fact]
    public async Task A_flight_that_opens_or_a_project_that_goes_meanwhile_ends_the_look()
    {
        _pilot.Apps.Add(("two", "example/two"));
        _pilot.Apps.Add(("three", "example/three"));
        _pilot.Installed["two"] = _pilot.Installed["three"] = "1.0";
        var source = new Counting();
        await using var projects = Projects(source);
        projects.Changed += () => _pilot.Apps.RemoveAll(a => a.App == "two");
        await projects.LookAsync(default);
        Assert.Equal([Project, "example/three"], source.Asked);
        _clock.Advance(AppProjects.Every);
        projects.Changed += () => _pilot.Flight = true;
        await projects.LookAsync(default);
        Assert.Equal(3, source.Asked.Count);
    }

    /// <summary>With no number of the program there is nothing to compare, so nobody is asked.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("1.0 beta")]
    [InlineData("7")]
    public async Task A_program_without_a_number_asks_nothing_and_says_so(string? installed)
    {
        _pilot.Installed["tool"] = installed;
        await using var projects = Projects();
        await projects.LookAsync(default);
        await projects.SavedAsync("tool");
        Assert.Empty(_asked);
        Assert.True(projects.Of("tool")!.Unmatched);
        _pilot.Installed["tool"] = "v1.0";
        await projects.LookAsync(default);
        Assert.Single(_asked);
        Assert.False(projects.Of("tool")!.Unmatched);
    }

    /// <summary>Not looked at yet: the daily look waits for it, a save does not.</summary>
    [Fact]
    public async Task Before_the_program_was_looked_at_only_a_save_asks()
    {
        _pilot.Installed.Clear();
        await using var projects = Projects();
        await projects.LookAsync(default);
        Assert.Empty(_asked);
        _answer = _ => new(HttpStatusCode.NotFound);
        await projects.SavedAsync("tool");
        Assert.Single(_asked);
        Assert.True(projects.Of("tool")!.Unmatched);
    }

    // What is told: H1-R7.

    private async Task Says(AppProjects projects, string tag)
    {
        _answer = _ => Tagged(tag);
        await projects.LookAsync(default);
    }

    /// <summary>H1-R7, cases 11 and 16: the wait is the one of the list, and a day that is still to come does not count.</summary>
    [Fact]
    public async Task A_higher_tag_is_told_a_day_after_it_was_first_seen()
    {
        Assert.Equal(1, AppVersions.WaitDays);
        await using var projects = Projects();
        await Says(projects, "v1.0.0");
        Assert.Equal(VersionVerdict.Same, Judge(projects));
        _clock.Advance(AppProjects.Every);
        await Says(projects, "v1.1");
        Assert.Equal(VersionVerdict.CantTell, Judge(projects));
        _clock.SetWall(_clock.GetUtcNow() - TimeSpan.FromDays(1));
        Assert.Equal(VersionVerdict.CantTell, Judge(projects));
        _clock.Advance(TimeSpan.FromDays(2));
        Assert.Equal(new(VersionAnswer.Newer, "1.1"), Judge(projects));
        // A higher one of today does not begin the wait anew, and the newest is named.
        await Says(projects, "v1.2");
        Assert.Equal(new(VersionAnswer.Newer, "1.2"), Judge(projects));
        // Another count of parts is a common form.
        _pilot.Installed["tool"] = "1.2.0.0";
        Assert.Equal(VersionVerdict.Same, Judge(projects));
    }

    /// <summary>H1-R7, case 14: a release every other day, over restarts and past what is kept.</summary>
    [Fact]
    public async Task A_release_every_other_day_is_told_from_the_second_day_on()
    {
        for (var day = 0; day < 30; day++)
        {
            await using var projects = Projects();
            await Says(projects, $"1.{day / 2 + 1}");
            Assert.Equal(day == 0 ? VersionVerdict.CantTell : new(VersionAnswer.Newer, $"1.{day / 2 + 1}"), Judge(projects));
            Assert.True(projects.Of("tool")!.List!.Apps["tool"].Seen.Count <= 10);
            _clock.Advance(AppProjects.Every);
        }
    }

    /// <summary>H1-R7: a tag that was taken back drops the higher ones.</summary>
    [Fact]
    public async Task A_withdrawn_tag_is_not_told_again()
    {
        await using var projects = Projects();
        foreach (var tag in new[] { "1.1", "2.0", "2.0" })
        {
            await Says(projects, tag);
            _clock.Advance(AppProjects.Every);
        }
        Assert.Equal(new(VersionAnswer.Newer, "2.0"), Judge(projects));
        await Says(projects, "1.1.0");
        var seen = projects.Of("tool")!.List!.Apps["tool"].Seen;
        // It was there before: its day is the first one.
        Assert.Equal(new SeenVersion("1.1", DateOnly.FromDateTime(Support.T0.UtcDateTime)), Assert.Single(seen));
        Assert.Equal(new(VersionAnswer.Newer, "1.1"), Judge(projects));
        // Taken back to the pilot's own, and out again: it waits anew.
        _clock.Advance(AppProjects.Every);
        await Says(projects, "1.0");
        Assert.Equal(VersionVerdict.Same, Judge(projects));
        _clock.Advance(AppProjects.Every);
        await Says(projects, "1.1");
        Assert.Equal(VersionVerdict.CantTell, Judge(projects));
    }

    [Fact]
    public async Task An_answer_without_a_number_says_nothing_and_a_failed_one_leaves_the_one_before()
    {
        await using var projects = Projects();
        await Says(projects, "1.1");
        _clock.Advance(AppProjects.Every);
        _answer = _ => new(HttpStatusCode.InternalServerError);
        await projects.LookAsync(default);
        Assert.Equal((new(VersionAnswer.Newer, "1.1"), false), (Judge(projects), projects.Of("tool")!.Unmatched));
        _clock.Advance(AppProjects.Every);
        await Says(projects, "latest");
        Assert.Equal((VersionVerdict.CantTell, true), (Judge(projects), projects.Of("tool")!.Unmatched));
        _clock.Advance(AppProjects.Every);
        await Says(projects, "1.1");
        Assert.Equal((new(VersionAnswer.Newer, "1.1"), false), (Judge(projects), projects.Of("tool")!.Unmatched));
        // Not reached for as long as the list may be old, it says nothing more.
        _clock.Advance(TimeSpan.FromDays(AppVersions.OldAfterDays + 1));
        Assert.Equal(VersionVerdict.CantTell, Judge(projects));
    }

    // The file.

    [Theory]
    [InlineData("nothing", false)]
    [InlineData("{}", false)]
    [InlineData("""{"projects":{"https://evil.example/a":{"asked":"2026-01-10T00:00:00Z","seen":[]}}}""", false)]
    [InlineData("""{"projects":{"example-air/example-tool":null}}""", false)]
    [InlineData("""{"projects":{"example-air/example-tool":{"asked":"2026-01-10T00:00:00Z","seen":[{"version":"<b>","day":"2026-01-01"}]}}}""", false)]
    [InlineData("""{"projects":{"example-air/example-tool":{"asked":"2026-01-10T00:00:00Z","made":"2026-01-09","seen":[]}}}""", false)]
    [InlineData("""{"projects":{"example-air/example-tool":{"asked":"2026-01-10T00:00:00Z","seen":[]}}}""", true)]
    public async Task A_file_that_is_not_understood_begins_anew(string text, bool understood)
    {
        await File.WriteAllTextAsync(Kept, text);
        _clock.SetWall(new(2026, 1, 10, 1, 0, 0, TimeSpan.Zero));
        await using var projects = Projects();
        await projects.LookAsync(default);
        Assert.Equal((understood ? 0 : 1, understood ? 0 : 1), (_asked.Count, _log.Count));
        Assert.DoesNotContain(_log, l => l.Contains("example", StringComparison.OrdinalIgnoreCase) || l.Contains("evil"));
    }

    /// <summary>Nobody knows what was asked, so nothing is.</summary>
    [Fact]
    public async Task While_the_file_can_t_be_read_nothing_is_asked()
    {
        await File.WriteAllTextAsync(Kept, """{"projects":{}}""");
        await using var projects = Projects();
        using (File.Open(Kept, FileMode.Open, FileAccess.Read, FileShare.None))
            for (var i = 0; i < 3; i++) await projects.LookAsync(default);
        Assert.Empty(_asked);
        Assert.Single(_log);
        await projects.LookAsync(default);
        Assert.Single(_asked);
    }

    // In the program.

    private sealed class World : IAsyncDisposable
    {
        public required Host Host { get; init; }
        public required InventedPc Pc { get; init; }
        public required ManualClock Clock { get; init; }
        public required Counting Source { get; init; }
        public required InstalledVersions Installed { get; init; }
        public required AppProjects Projects { get; init; }
        public required AppUpdatesService Service { get; init; }
        public required AppVersions List { get; init; }

        /// <param name="project">As the settings file has it.</param>
        public static async Task<World> Start(TempFolder folder, string project = "", string? pin = null, string version = "1.0.0.0")
        {
            var pc = new InventedPc();
            pc.Pc.Versions[ToolPath] = version;
            string hash;
            using (var file = pc.Pc.Open(ToolPath)) hash = file!.Sha256;
            var settings = Path.Combine(folder.Path, "replay");
            if (!File.Exists(Path.Combine(settings, "settings.json")))
                new JsonSettingsStore(settings, _ => { }).Save(SetupSettings.Empty with { Stored = true, Apps = [new(Tool, "Example Tool", ToolPath, hash, true, AppMoment.OnStart, false, Project: project)] });
            var host = await Host.Start(new QuietSource(), folder: folder, apps: pc.Parts, starting: pc.Starting, pin: pin);
            var (clock, source) = (new ManualClock(), new Counting());
            var list = AppUpdatesService.ListOf(null, host.Setup, host.Hub, host.DataFolder, clock, host.Log.Enqueue);
            var installed = new InstalledVersions(pc.Pc, host.Apps!, () => WayPoint.App.Services.AppVersionWays, () => host.Latest.Flight is not null, clock, host.Log.Enqueue);
            var projects = AppUpdatesService.ProjectsOf(source, host.Setup, host.Hub, installed, host.DataFolder, clock, host.Log.Enqueue);
            var service = new AppUpdatesService(host.Apps!, host.Setup, host.Hub, list, installed, () => WayPoint.App.Services.AppVersionWays, host.DataFolder, clock, host.Log.Enqueue, projects);
            installed.Start();
            clock.Advance(AppVersions.First);
            for (var i = 0; i < 1000 && !installed.All.ContainsKey(Tool); i++) await Task.Delay(5);
            Assert.True(installed.All.ContainsKey(Tool));
            return new() { Host = host, Pc = pc, Clock = clock, Source = source, Installed = installed, Projects = projects, Service = service, List = list };
        }

        public async Task<(HttpStatusCode Status, JsonElement Body)> Save(string project, string? id = null) =>
            await Host.Post("/api/setup/apps/project", new { id = id ?? Tool, project, version = Host.Setup.Version });

        public async Task<JsonElement> Setup() => await Host.Http.GetFromJsonAsync<JsonElement>("/api/setup");

        public async ValueTask DisposeAsync()
        {
            await Projects.DisposeAsync();
            await Installed.DisposeAsync();
            await List.DisposeAsync();
            await Service.DisposeAsync();
            await Host.DisposeAsync();
        }
    }

    private static JsonElement Row(JsonElement setup, string id) => setup.GetProperty("apps").GetProperty("groups").EnumerateArray()
        .SelectMany(g => g.GetProperty("apps").EnumerateArray()).Single(a => a.GetProperty("id").GetString() == id);
    private static string? Text(JsonElement of, string field) => of.TryGetProperty(field, out var value) ? value.ToString() : null;

    [Fact]
    public async Task A_saved_project_is_asked_at_once_and_told_as_any_other_app()
    {
        await using var world = await World.Start(_folder);
        Assert.Equal(("", null, null), (Text(Row(await world.Setup(), Tool), "project"), Text(Row(await world.Setup(), Tool), "unmatched"), Text((await world.Setup()).GetProperty("appVersions"), "projects")));
        var (status, body) = await world.Save("https://github.com/example-air/example-tool/releases");
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        Assert.Equal([Project], world.Source.Asked);
        var row = Row(body, Tool);
        Assert.Equal((Project, "cantTell", "True", null), (Text(row, "project"), Text(row, "verdict"), Text(row, "listed"), Text(row, "unmatched")));
        Assert.Equal("https://github.com/example-air/example-tool/releases/latest", Text(row, "page"));
        Assert.Equal("True", Text(body.GetProperty("appVersions"), "projects"));

        // The day alone does it. No list of wayPoint's own is needed.
        world.Clock.Advance(TimeSpan.FromDays(1));
        var told = Assert.Single(world.Host.Latest.AppUpdates!.Apps);
        Assert.Equal((Tool, "Example Tool", "1.0.0.0", "1.1.0"), (told.Id, told.Name, told.Installed, told.Newest));
        Assert.Contains(Tool, world.Host.Latest.AppUpdates.Flows["justFly"]);

        // "Not this version" holds for this project, and not for the next one.
        await world.Host.Ok("/api/apps/updates/skip", new { id = Tool });
        Assert.Null(world.Host.Latest.AppUpdates);
        Assert.Equal("leftOut", Text(Row(await world.Setup(), Tool), "verdict"));
        await world.Save("example/other");
        world.Clock.Advance(TimeSpan.FromDays(1));
        Assert.NotNull(world.Host.Latest.AppUpdates);

        // Nothing typed: it is forgotten, and nothing is asked.
        (_, body) = await world.Save(" ");
        row = Row(body, Tool);
        Assert.Equal(("", null, null), (Text(row, "project"), Text(row, "listed"), Text(row, "page")));
        Assert.Null(Text(body.GetProperty("appVersions"), "projects"));
        Assert.Null(world.Host.Latest.AppUpdates);
        Assert.Equal(2, world.Source.Asked.Count);
        Assert.False(File.Exists(Path.Combine(world.Host.DataFolder, AppProjects.FileName)));
    }

    /// <summary>H2.4: the save itself says that there is nothing to compare.</summary>
    [Fact]
    public async Task The_answer_to_the_save_says_when_the_versions_can_t_be_compared()
    {
        await using (var world = await World.Start(_folder))
        {
            world.Source.Says = new(ProjectSaid.NoVersion);
            Assert.Equal("True", Text(Row((await world.Save(Project)).Body, Tool), "unmatched"));
            // With the switch off nothing is said, and nothing is asked.
            await world.Host.Setup("app-versions", new { on = false });
            Assert.Null(Text(Row((await world.Save("example/other")).Body, Tool), "unmatched"));
            Assert.Single(world.Source.Asked);
        }
        using var other = new TempFolder();
        await using var letters = await World.Start(other, version: "1.0 beta");
        Assert.Equal("True", Text(Row((await letters.Save(Project)).Body, Tool), "unmatched"));
        Assert.Empty(letters.Source.Asked);
    }

    /// <summary>H1-R6: one more than are asked for is refused with a reason of its own, and nothing of it is kept or asked.</summary>
    [Fact]
    public async Task An_eleventh_project_is_refused_when_it_is_saved()
    {
        PilotApp App(int i, string project) => new($"x-{i}", $"Example {i}", $@"C:\ExampleApps\{i}.exe", "ab", true, AppMoment.OnStart, false, Project: project);
        await using var world = await World.Start(_folder);
        async Task Have(int projects) => Assert.Equal(SetupResult.Ok, await world.Host.Setup.AppsAsync(s => s with
        {
            Apps = [s.Apps!.Single(a => a.Id == Tool) with { Project = "" }, .. Enumerable.Range(1, projects).Select(i => App(i, $"example/tool{i}")), App(99, "Example/Tool1")],
        }, world.Host.Setup.Version));
        string Now(string id) => world.Host.Setup.Settings.Apps!.Single(a => a.Id == id).Project;

        await Have(10);
        var (status, body) = await world.Save(Project);
        Assert.Equal((HttpStatusCode.Conflict, "too-many-projects"), (status, body.Code()));
        Assert.Equal("wayPoint asks about 10 projects at most. Clear one first.", body.GetProperty("error").GetProperty("message").GetString());
        Assert.Equal("", Now(Tool));
        Assert.Empty(world.Source.Asked);
        // One that is asked for already is no other one, and a project may be changed for another.
        Assert.Equal(HttpStatusCode.OK, (await world.Save("EXAMPLE/tool2")).Status);
        Assert.Equal(HttpStatusCode.OK, (await world.Save("")).Status);
        Assert.Equal(HttpStatusCode.OK, (await world.Save("example/changed", "x-3")).Status);
        // Room again.
        Assert.Equal(HttpStatusCode.OK, (await world.Save("", "x-4")).Status);
        Assert.Equal(HttpStatusCode.OK, (await world.Save(Project)).Status);

        // A file with more: one of the first ten may be saved again, one behind them not.
        await Have(12);
        Assert.Equal(HttpStatusCode.OK, (await world.Save("example/tool10", "x-10")).Status);
        Assert.Equal("too-many-projects", (await world.Save("example/tool11", "x-11")).Body.Code());
        Assert.Equal(HttpStatusCode.OK, (await world.Save("", "x-11")).Status);
    }

    /// <summary>H1-R1: refused when it is saved, with nothing kept and nothing asked.</summary>
    [Fact]
    public async Task What_is_no_project_is_refused_by_the_route()
    {
        await using var world = await World.Start(_folder);
        foreach (var typed in NoProjects)
        {
            var (status, body) = await world.Save(typed);
            Assert.True((status, body.Code()) == (HttpStatusCode.BadRequest, "bad-project"), typed);
            Assert.Equal(AppProject.Refused, body.GetProperty("error").GetProperty("message").GetString());
        }
        Assert.Equal("no-project", (await world.Save(Project, "volanta")).Body.Code());
        Assert.Equal("own-rules", (await world.Save(Project, "vpilot")).Body.Code());
        Assert.Equal("unknown-app", (await world.Save(Project, "x-nothing")).Body.Code());
        Assert.Equal("setup-changed", (await world.Host.Post("/api/setup/apps/project", new { id = Tool, project = Project, version = "old" })).Body.Code());
        Assert.Equal(HttpStatusCode.BadRequest, (await world.Host.Post("/api/setup/apps/project", new { id = Tool, version = world.Host.Setup.Version })).Status);
        Assert.Equal("", Assert.Single(world.Host.Setup.Settings.Apps!).Project);
        Assert.Empty(world.Source.Asked);
        Assert.Empty(world.Host.Opener.Opened);
    }

    /// <summary>H1-R4: a settings file changed by hand holds a bad project, or one for an app wayPoint knows.</summary>
    [Theory]
    [InlineData("https://evil.example/a/b")]
    [InlineData("127.0.0.1/a")]
    [InlineData("example/..")]
    [InlineData("example/tool?x=1")]
    public async Task A_bad_project_in_the_settings_makes_no_request(string project)
    {
        await using var world = await World.Start(_folder, project);
        await world.Projects.LookAsync(default);
        await world.Projects.SavedAsync(Tool);
        Assert.Empty(world.Source.Asked);
        var setup = await world.Setup();
        Assert.Equal(("", null), (Text(Row(setup, Tool), "project"), Text(Row(setup, Tool), "listed")));
        Assert.Null(Text(setup.GetProperty("appVersions"), "projects"));
        var known = new PilotApp("volanta", "Volanta", InventedPc.Volanta, "ab", true, AppMoment.OnStart, false, Project: Project);
        Assert.Null(AppProject.Of(known, WayPoint.App.Services.KnownApps));
    }

    /// <summary>H1-R4: a file from before there were projects, and one with none for an app.</summary>
    [Theory]
    [InlineData("")]
    [InlineData(",\"project\":null")]
    public void Settings_without_a_project_are_read(string project)
    {
        File.WriteAllText(Path.Combine(_folder.Path, "settings.json"),
            """{"stored":true,"scenarios":[],"tools":{},"apps":[{"id":"x-1","name":"Example Tool","path":"C:\\ExampleApps\\x.exe","sha256":"ab","on":true,"moment":"onStart","close":false,"options":""PROJECT}]}""".Replace("PROJECT", project));
        Assert.Equal("", Assert.Single(new JsonSettingsStore(_folder.Path, _log.Add).Load()!.Apps!).Project);
    }

    /// <summary>H1-R5: the project reaches a phone, the tablet, a log or a report.</summary>
    [Fact]
    public async Task A_device_and_the_log_learn_nothing_of_the_project()
    {
        var pin = Pins.NewPin();
        await using var world = await World.Start(_folder, Project, pin);
        var host = world.Host;
        async Task<(HttpStatusCode Status, string Body)> Ask(HttpClient at, string token, string path, object? body = null)
        {
            using var request = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, path) { Content = body is null ? null : JsonContent.Create(body) };
            request.Headers.Add("X-WayPoint-Token", token);
            using var answer = await at.SendAsync(request);
            return (answer.StatusCode, await answer.Content.ReadAsStringAsync());
        }
        var here = await LockHostTests.Unlock(host, pin);
        Assert.Equal(HttpStatusCode.OK, (await Ask(host.Http, here, "/api/settings/phone", new { on = true })).Status);
        using var phone = host.PhoneClient();
        var unlocked = await phone.PostAsJsonAsync("/api/lock/unlock", new { pin });
        var device = (await unlocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        await world.Projects.LookAsync(default);
        world.Source.Says = new(ProjectSaid.NoVersion);
        world.Clock.Advance(AppProjects.Every);
        Assert.Contains(Project, (await Ask(host.Http, here, "/api/setup")).Body);

        Assert.NotNull(host.Latest.AppUpdates);
        var told = new List<string> { (await Ask(phone, device, "/api/setup")).Body, (await Ask(phone, device, "/api/state")).Body, JsonSerializer.Serialize(host.Latest, WayPoint.Core.Session.Snapshot.Json) };
        await world.Projects.LookAsync(default);
        Assert.Contains("\"unmatched\":true", (await Ask(host.Http, here, "/api/setup")).Body);
        told.Add((await Ask(phone, device, "/api/setup")).Body);
        Assert.Equal(HttpStatusCode.Forbidden, (await Ask(phone, device, "/api/setup/apps/project", new { id = Tool, project = "", version = host.Setup.Version })).Status);
        Assert.Equal(Project, Assert.Single(host.Setup.Settings.Apps!).Project);
        told.AddRange(host.Log);
        Assert.All(told, t =>
        {
            foreach (var word in new[] { "example-air", "example-tool", "github.com", "\"project\"", "unmatched" }) Assert.DoesNotContain(word, t, StringComparison.OrdinalIgnoreCase);
        });
        Assert.DoesNotContain(host.Log, l => l.Contains("Example Tool") || l.Contains(Tool));
        Assert.DoesNotContain("example", host.Setup.Settings.Apps![0].ToString().Replace(Tool, ""));
    }

    /// <summary>H1-R5: whatever goes wrong, no line of the log names the project.</summary>
    [Fact]
    public async Task No_fault_brings_the_project_into_the_log()
    {
        await using var projects = Projects();
        foreach (var fault in new Func<string, HttpResponseMessage>[]
        {
            at => throw new HttpRequestException(at), at => throw new IOException(at), at => throw new InvalidOperationException(at), _ => new(HttpStatusCode.BadGateway), _ => new(HttpStatusCode.TooManyRequests), _ => new(HttpStatusCode.NotFound), _ => Body("{"),
        })
        {
            _answer = fault;
            await projects.LookAsync(default);
            _clock.Advance(AppProjects.Every);
        }
        Assert.Equal(7, _asked.Count);
        Assert.NotEmpty(_log);
        Assert.DoesNotContain(_log, l => l.Contains("example", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>What "Forget this app" promises.</summary>
    [Fact]
    public async Task A_forgotten_app_takes_its_project_out_of_every_file()
    {
        await using var world = await World.Start(_folder);
        await world.Save(Project);
        var file = Path.Combine(world.Host.DataFolder, AppProjects.FileName);
        Assert.Contains(Project, await File.ReadAllTextAsync(file));
        // The id is made of the program's place: added again it is the same, so an answer that stayed would hold for the new app.
        world.Clock.Advance(TimeSpan.FromDays(1));
        await world.Host.Ok("/api/apps/updates/skip", new { id = Tool });
        var answers = Path.Combine(world.Host.DataFolder, VersionAnswers.FileName);
        Assert.Contains(Tool, await File.ReadAllTextAsync(answers));
        await world.Host.Setup("apps/app", new { id = Tool, forget = true });
        Assert.False(File.Exists(file));
        Assert.DoesNotContain(Tool, await File.ReadAllTextAsync(answers));
        Assert.DoesNotContain("example-air", await File.ReadAllTextAsync(Path.Combine(_folder.Path, "replay", "settings.json")));
    }

    [Fact]
    public async Task Nothing_is_asked_during_a_flight_and_after_it_the_next_look_does()
    {
        await using var world = await World.Start(_folder);
        var id = (await world.Host.Ok("/api/flights", Calls.Free)).GetProperty("flight").GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await world.Save(Project)).Status);
        await world.Projects.LookAsync(default);
        Assert.Empty(world.Source.Asked);
        await world.Host.Ok($"/api/flights/{id}/cancel");
        for (var i = 0; i < 1000 && world.Host.Latest.Flight is not null; i++) await Task.Delay(5);
        await world.Projects.LookAsync(default);
        Assert.Single(world.Source.Asked);
    }

    /// <summary>The loop itself: the first look comes 60 s after the start, and the kept answer is there before it.</summary>
    [Fact]
    public async Task The_kept_answer_is_read_with_the_start_and_the_first_look_comes_later()
    {
        await using (var first = Projects()) await first.LookAsync(default);
        _clock.Advance(AppProjects.Every);
        await using var projects = Projects();
        projects.Start();
        async Task Until(Func<bool> done)
        {
            for (var i = 0; i < 1000 && !done(); i++) await Task.Delay(5);
            Assert.True(done());
        }
        await Until(() => _clock.TimersCreated > 0);
        Assert.Equal((VersionAnswer.Newer, 1), (Judge(projects).Answer, _asked.Count));
        _clock.Advance(AppVersions.First);
        await Until(() => _asked.Count == 2);
    }
}
