using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Pages;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>
/// The page's link to GitHub, up to the press of it in wayPoint's own window. Nothing is opened: what would go to the
/// browser is only written down.
/// </summary>
[Collection(WebView2Tests.Shown)]
public sealed class ReportLinkTests : IDisposable
{
    private readonly DesktopRig _rig = new();

    public void Dispose() => _rig.Dispose();

    /// <summary>Links the page made (report.test.ts holds them to it), one as long as it may be.</summary>
    private static IReadOnlyList<string> Links() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "report", "links.json"))).RootElement.EnumerateArray()
            .Select(l => l.GetProperty("href").GetString()!).ToList();

    /// <summary>As the sheet has it: the press also draws the link anew.</summary>
    [RuntimeFact]
    public async Task The_longest_link_goes_whole_from_the_window_to_the_browser()
    {
        var link = Links().MaxBy(l => l.Length)!;
        await using var pages = await LocalPages.Start(_ =>
            $"<!doctype html><a target='_blank' rel='noreferrer' onclick='this.textContent = \"Open again\"' href=\"{link.Replace("&", "&amp;")}\">Open on GitHub</a>");
        var window = await _rig.Opened(pages.Origin);
        await window.ScriptAsync("document.querySelector('a').click()");
        await DesktopRig.Until(() => _rig.Opener.Clicked.Count > 0, "the link at the opener");
        Assert.Equal(link, Assert.Single(_rig.Opener.Clicked).AbsoluteUri);
        Assert.Equal("true", await window.ScriptAsync("document.querySelector('a').textContent === 'Open again'"));
        Assert.Equal(0, _rig.Browser);
    }

    /// <summary>The tests without the real browser: they run beside all others.</summary>
    public sealed class WithoutBrowser
    {
        [Fact]
        public void Windows_is_given_the_link_as_the_page_made_it_and_only_after_a_click()
        {
            Assert.Contains(Links(), l => l.Length is > 1980 and <= 2000);
            foreach (var link in Links())
            {
                var address = new Uri(link);
                Assert.Equal(link, address.AbsoluteUri);
                Assert.Equal(PageVerdict.Browser, DesktopWindow.Verdict(new Uri("http://127.0.0.1:9317/"), address));
                var rules = new PageRules([new Uri("http://127.0.0.1:9317")]);
                Assert.Equal((PageVerdict.Browser, PageVerdict.Refuse), (rules.Page(address, clicked: true), rules.Page(address, clicked: false)));
            }
        }
    }
}
