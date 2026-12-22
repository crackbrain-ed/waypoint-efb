using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Network;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Plugins.Vatsim;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>Filing through a network's plugin (K19): the core decides whether, when and that it is once, whatever the plugin does.</summary>
public sealed class FilingPluginTests
{
    private const string Message = "(FPL-XAMPLE1-IS\n-XTWN/M-S/S\n-XEXA1003\n-N0420F250 XAAAB DCT XAAAC\n-XEXB0035 XEXC\n-0)";

    /// <summary>A network with a filing page of its own, that reads and presses as VATSIM's plugin does unless told otherwise.</summary>
    internal sealed class Files(string id) : IPlugin, IFlyingNetwork, IFilingPage, IFilesPlans
    {
        private readonly VatsimPlugin _as = new();
        public int Asked;
        public Func<string, Answer<FilingLook>>? Reads;
        public Func<FilingHandOver, IOpenForm, CancellationToken, Task<Answer<ActState>>>? Does;

        public PluginManifest Manifest { get; init; } = Declared(id);
        public FlyingNetworkFacts Facts { get; init; } = new() { Names = [$"Example {id}"], Filing = DoneBy.Page, FilingLinkKey = Tools.FiledOn };
        public void Start(IPluginHost host) { }
        public Answer<FilingLook> Read(string json) => Reads is { } reads ? reads(json) : Own(json);
        public Answer<FilingLook> Own(string json) => ((IFilingPage)_as).Read(json);
        public Task<Answer<ActState>> Press(FilingHandOver plan, IOpenForm form, CancellationToken ct) => _as.FileAsync(plan, form, ct);

        public Task<Answer<ActState>> FileAsync(FilingHandOver plan, IOpenForm form, CancellationToken ct)
        {
            Interlocked.Increment(ref Asked);
            return Does is { } does ? does(plan, form, ct) : Press(plan, form, ct);
        }
    }

    private static PluginManifest Declared(string id) => Manifested(id, PluginKind.Network, Capability.PageWindow, Capability.File) with
    {
        Sites = [new(id, $"Site {id}", TimeSpan.FromSeconds(1), 1000, 9000, $"opened {id}", "open it") { Use = SiteUse.Pages, Hosts = [$"{id}.example"] }],
        Filing = new($"{id}.example", "/file", "raw") { Script = "filing", Button = "File" },
    };

    private static string LinkOf(string host, string path = "/file") => $"https://{host}{path}?raw={Uri.EscapeDataString(Message)}";

    private sealed class Told : IFilingJobTold
    {
        public readonly List<FilingStep> Steps = [];
        public int Asked;
        public bool Switch = true;
        public Action? Asking;
        public readonly TaskCompletionSource WasAsked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public FilingAt At => Steps[^1].At;
        public void Step(FilingStep step) { lock (Steps) Steps.Add(step); }
        public bool SwitchedOn => Switch;
        public Task<bool> MayPressAsync()
        {
            Asked++;
            WasAsked.TrySetResult();
            Asking?.Invoke();
            return Task.FromResult(true);
        }
        public void NoWindow() { lock (Steps) Steps.Add(new(FilingAt.NoRuntime)); }
    }

    /// <summary>A window with the network's form, its page scripted, on a clock the test moves.</summary>
    private sealed class Desk
    {
        public readonly ScriptedPages Pages = new();
        public readonly ManualClock Clock = new();
        public readonly Told Told = new();
        public readonly List<string> Log = [];
        public readonly FilingWindow Window;
        public readonly PluginRegistry Registry;

        public Desk(params Files[] plugins)
        {
            var (registry, log) = Started(plugins);
            Registry = registry;
            PluginLog = log;
            Window = new(Pages, Clock, job => new("Sign in to myVATSIM · wayPoint", "myVATSIM · wayPoint", job.Address,
                new PageRules([new(job.Address.GetLeftPart(UriPartial.Authority))]), "", []), l => { lock (Log) Log.Add(l); });
        }

        public System.Collections.Concurrent.ConcurrentQueue<string> PluginLog { get; }
        public int Clicks => Pages.Windows.Sum(w => w.Clicks);

        public void File(string network, FilingText? text = null)
        {
            var on = NetworkFiling.Of(Registry, network)!;
            var address = new Uri(LinkOf($"{network}.example"));
            Window.File(new("f1", "p1", address, text ?? on.TextIn(address), false, Told) { On = on });
        }

        public async Task Look(double seconds = 0.5)
        {
            Clock.Advance(TimeSpan.FromSeconds(seconds));
            await Window.LookAsync().WaitAsync(TimeSpan.FromSeconds(30));
        }

        public async Task Looks(int times) { for (var i = 0; i < times; i++) await Look(); }

        /// <summary>Until the flight was asked for its yes; the look that asked goes on.</summary>
        public async Task<Task> UntilAsked()
        {
            for (var i = 0; i < 100; i++)
            {
                Clock.Advance(FilingWindow.Every);
                var look = Window.LookAsync();
                await Task.WhenAny(look, Told.WasAsked.Task).WaitAsync(TimeSpan.FromSeconds(30));
                if (Told.Asked > 0) return look;
            }
            throw new Xunit.Sdk.XunitException("never asked");
        }
    }

    // Risk 1: a plan filed with the switch off, or twice.

    [Fact]
    public async Task A_plan_is_filed_by_one_press_and_no_look_after_it_presses_again()
    {
        var plugin = new Files("one");
        var desk = new Desk(plugin);
        desk.File("one");
        await desk.Looks(60);
        Assert.Equal((1, 1, 1, FilingAt.Pressed), (desk.Clicks, desk.Told.Asked, plugin.Asked, desk.Told.At));
    }

    [Fact]
    public async Task The_switch_turned_off_at_the_last_moment_files_nothing_and_the_plugin_is_not_asked()
    {
        var plugin = new Files("one");
        var desk = new Desk(plugin);
        desk.Told.Asking = () => desk.Told.Switch = false;
        desk.File("one");
        await desk.Looks(60);
        Assert.Equal((0, 1, 0, FilingAt.CantTell), (desk.Clicks, desk.Told.Asked, plugin.Asked, desk.Told.At));
    }

    [Theory]
    [InlineData("throws", 0)]
    [InlineData("can't tell", 0)]
    [InlineData("says done", 0)]
    [InlineData("presses twice", 1)]
    [InlineData("two at once", 1)]
    [InlineData("presses and throws", 1)]
    [InlineData("presses and can't tell", 1)]
    public async Task Whatever_the_plugin_does_the_page_gets_one_press_at_most_and_it_is_never_asked_again(string mode, int clicks)
    {
        var plugin = new Files("one");
        var second = new List<string?>();

        plugin.Does = async (plan, form, ct) =>
        {
            Answer<ActState> said;
            switch (mode)
            {
                case "throws": throw new InvalidOperationException("no");
                case "can't tell": return Answer.CantTell<ActState>("no");
                case "says done": return Answer.Of(ActState.Done);
                case "two at once":
                    using (var go = new ManualResetEventSlim())
                    {
                        var both = Enumerable.Range(0, 2).Select(_ => Task.Run(async () => { go.Wait(ct); return await plugin.Press(plan, form, ct); }, ct)).ToList();
                        go.Set();
                        return (await Task.WhenAll(both))[0];
                    }
                default:
                    said = await plugin.Press(plan, form, ct);
                    if (mode == "presses twice") second.Add((await form.PressAsync(ct)).CantTell);
                    if (mode == "presses and throws") throw new InvalidOperationException("no");
                    return mode == "presses and can't tell" ? Answer.CantTell<ActState>("no") : said;
            }
        };
        var desk = new Desk(plugin);
        desk.File("one");
        await desk.Looks(60);
        Assert.Equal((clicks, 1, 1), (desk.Clicks, desk.Told.Asked, plugin.Asked));
        // What went to the page is told as pressed; what did not is never told as not filed.
        Assert.Equal(clicks == 1 ? FilingAt.Pressed : FilingAt.CantTell, desk.Told.At);
        Assert.Equal(clicks, desk.Pages.Window.Commands.Count(c => c == "press!"));
        Assert.All(second, s => Assert.NotNull(s));
    }

    [Fact]
    public async Task A_plugin_that_hands_on_the_press_too_late_presses_nothing()
    {
        var wait = new TaskCompletionSource();
        var plugin = new Files("one");
        plugin.Does = async (plan, form, ct) => { await wait.Task; return await plugin.Press(plan, form, ct); };
        var desk = new Desk(plugin);
        desk.File("one");
        var look = await desk.UntilAsked();
        desk.Clock.Advance(FilingWindow.YesLasts + TimeSpan.FromSeconds(1));
        wait.SetResult();
        await look.WaitAsync(TimeSpan.FromSeconds(30));
        await desk.Looks(20);
        Assert.Equal((0, 1, FilingAt.CantTell), (desk.Clicks, plugin.Asked, desk.Told.At));
    }

    /// <summary>The plugin keeps the form and uses it when its call is over, also after wayPoint gave the call up.</summary>
    [Fact]
    public async Task A_form_kept_past_the_call_presses_nothing()
    {
        IOpenForm? kept = null;
        FilingHandOver? had = null;
        var plugin = new Files("one") { Does = (plan, form, _) => { (kept, had) = (form, plan); return Task.FromResult(Answer.CantTell<ActState>("later")); } };
        var desk = new Desk(plugin);
        desk.File("one");
        await (await desk.UntilAsked()).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.False((await plugin.Press(had!, kept!, default)).Known);
        Assert.Equal((0, FilingAt.CantTell), (desk.Clicks, desk.Told.At));
    }

    /// <summary>#86: taken back while the plugin has the press and has not handed it on.</summary>
    [Fact]
    public async Task A_filing_taken_back_before_the_press_is_handed_on_is_given_up_and_not_after()
    {
        foreach (var handedOn in new[] { false, true })
        {
            TaskCompletionSource there = new(), wait = new();
            var plugin = new Files("one");
            plugin.Does = async (plan, form, ct) =>
            {
                var early = handedOn ? await plugin.Press(plan, form, ct) : (Answer<ActState>?)null;
                there.SetResult();
                await wait.Task;
                return early ?? await plugin.Press(plan, form, ct);
            };
            var desk = new Desk(plugin);
            Assert.False(desk.Window.TakeBack());
            desk.File("one");
            var look = await desk.UntilAsked();
            await there.Task.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal(!handedOn, desk.Window.TakeBack());
            wait.SetResult();
            await look.WaitAsync(TimeSpan.FromSeconds(30));
            await desk.Looks(20);
            Assert.Equal((handedOn ? 1 : 0, 1), (desk.Clicks, desk.Told.Asked));
        }
    }

    [Fact]
    public async Task The_window_stopped_while_the_plugin_has_the_press_presses_nothing()
    {
        TaskCompletionSource there = new(), wait = new();
        var plugin = new Files("one");
        var late = new TaskCompletionSource<Answer<ActState>>();
        plugin.Does = async (plan, form, _) => { there.SetResult(); await wait.Task; late.SetResult(await plugin.Press(plan, form, default)); return await late.Task; };
        var desk = new Desk(plugin);
        desk.File("one");
        var look = await desk.UntilAsked();
        await there.Task.WaitAsync(TimeSpan.FromSeconds(30));
        desk.Window.Stop();
        wait.SetResult();
        Assert.False((await late.Task.WaitAsync(TimeSpan.FromSeconds(30))).Known);
        await look.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal((0, false), (desk.Clicks, desk.Window.Busy));
        Assert.DoesNotContain("press!", desk.Pages.Window.Commands);
    }

    /// <summary>The form is settled by when the page was read, not by how long the plugin took over it.</summary>
    [Fact]
    public async Task A_slow_reading_does_not_make_the_form_settled()
    {
        var plugin = new Files("one");
        var desk = new Desk(plugin);
        int reads = 0, atTheYes = 0;
        plugin.Reads = json => { if (++reads == 2) desk.Clock.Advance(TimeSpan.FromSeconds(5)); return plugin.Own(json); };
        desk.Told.Asking = () => atTheYes = reads;
        desk.File("one");
        await desk.Looks(60);
        // The second look, 5 s in the reading, is as old as its page: only a later one finds the form settled.
        Assert.True(atTheYes > 2, $"{atTheYes} reads");
        Assert.Equal((1, 1), (desk.Told.Asked, desk.Clicks));
    }

    [Theory]
    [InlineData("throws")]
    [InlineData("can't tell")]
    [InlineData("NaN")]
    [InlineData("no fields")]
    [InlineData("less than none")]
    public async Task A_form_the_plugin_cannot_read_is_never_pressed(string mode)
    {
        var good = new FilingLook(true, false, false, 1, 0, 1, 1, ImmutableDictionary<string, string?>.Empty);
        var plugin = new Files("one")
        {
            Reads = _ => mode switch
            {
                "throws" => throw new InvalidOperationException(), "can't tell" => Answer.CantTell<FilingLook>("no"), "NaN" => Answer.Of(good with { Origin = double.NaN }),
                "no fields" => Answer.Of(good with { Fields = null! }), _ => Answer.Of(good with { Errors = -1 }),
            },
        };
        var desk = new Desk(plugin);
        desk.File("one");
        await desk.Looks(150);
        Assert.Equal((0, 0, 0, FilingAt.NoAnswer), (desk.Clicks, desk.Told.Asked, plugin.Asked, desk.Told.At));
    }

    [Fact]
    public void Without_the_plugin_its_page_or_its_action_there_is_nothing_to_file_with()
    {
        var one = Declared("one");
        Assert.Null(NetworkFiling.Of(null, "one"));
        Assert.Null(NetworkFiling.Of(Started([new Files("one")]).Registry, null));
        Assert.Null(NetworkFiling.Of(Started([new Files("one")]).Registry, "two"));
        Assert.Null(NetworkFiling.Of(Started([new Files("one") { Manifest = one with { Filing = null } }]).Registry, "one"));
        Assert.Null(NetworkFiling.Of(Started([new Files("one") { Facts = new() { Filing = DoneBy.None, FilingLinkKey = Tools.FiledOn } }]).Registry, "one"));
        Assert.Null(NetworkFiling.Of(Started([new Files("one") { Manifest = one with { Name = "" } }]).Registry, "one"));
        Assert.True(NetworkFiling.Of(Started([new Files("one")]).Registry, "one")!.InWindow);
        // Only a link: the pilot files on the page it opens.
        Assert.False(NetworkFiling.Of(Started([new Files("one") { Facts = new() { Filing = DoneBy.Link, FilingLinkKey = Tools.FiledOn } }]).Registry, "one")!.InWindow);
    }

    // Risk 2: plan text as a part of the script.

    [Theory]
    [InlineData("DCT\"});document.forms[0].submit();({\"")]
    [InlineData("</script><script>alert(1)</script>")]
    [InlineData("\u2028'`${1}\\")]
    [InlineData("press\",\"origin\":9,\"x\":\"")]
    public async Task Plan_text_goes_to_the_page_as_a_value_and_as_the_core_sent_it(string route)
    {
        var values = new Dictionary<string, string>
        {
            ["callsign"] = "XAMPLE1", ["type"] = "XTWN", ["departure"] = "XEXA", ["destination"] = "XEXB", ["alternate"] = "", ["level"] = "F250",
            ["offBlock"] = "1003", ["route"] = route, ["speed"] = "420", ["remarks"] = route,
        };
        var command = await Sent(values, null);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(FilingPageScript.Press(values, 1)), command), command.ToJsonString());
        Assert.Equal(["do", "origin", "values"], command.AsObject().Select(p => p.Key).Order());
        Assert.Equal((route, route), ((string?)command["values"]!["route"], (string?)command["values"]!["remarks"]));
        Assert.DoesNotContain(route, VatsimForm.Place.Script);
    }

    [Fact]
    public void The_script_is_a_file_built_into_the_plugin_whatever_the_link_and_clicks_in_one_place()
    {
        using var text = new StreamReader(typeof(VatsimPlugin).Assembly.GetManifestResourceStream("WayPoint.Plugins.Vatsim.filing.js")!);
        var script = text.ReadToEnd();
        var pages = new PluginPages(null, () => VatsimForm.Plugins);
        foreach (var link in new[] { LinkOf("my.vatsim.net", "/pilots/flightplan"), "https://my.vatsim.net/pilots/flightplan?raw=%22%7D)%3Balert(1)" })
            Assert.Equal("function (command) {\n" + PageSigns.Robot + PageSigns.SignIn + script + "\n}", pages.Filing(VatsimForm.On, new(link))!.Script);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(script, @"\.click\("));
        Assert.DoesNotMatch(@"dispatchEvent|\.submit\(|cookie|localStorage|sessionStorage|fetch\(|XMLHttp|\beval\b|new Function|innerHTML|\.value\s*=[^=]", script);
    }

    /// <summary>The one press as the page got it, on a form that shows these values besides the plan's own.</summary>
    private static async Task<JsonNode> Sent(Dictionary<string, string> shown, Func<Files, FilingHandOver, IOpenForm, CancellationToken, Task<Answer<ActState>>>? does)
    {
        var plugin = new Files("one");
        if (does is not null) plugin.Does = (plan, form, ct) => does(plugin, plan, form, ct);
        var desk = new Desk(plugin);
        foreach (var (field, value) in shown) desk.Pages.Shown[field] = value;
        desk.File("one", new(shown["callsign"], shown["type"], shown["departure"], shown["offBlock"], shown["level"], shown["route"], shown["destination"],
            shown["alternate"] is { Length: > 0 } alternate ? alternate : null));
        await desk.Looks(60);
        Assert.Equal((1, 1), (desk.Clicks, plugin.Asked));
        return JsonNode.Parse(Assert.Single(desk.Pages.Window.Pressed))!;
    }

    /// <summary>
    /// What is pressed is the core's: the plugin gets no say in the document or in a value, more, fewer or other ones. Whatever it
    /// makes of its hand-over, the page is told exactly what was judged.
    /// </summary>
    [Fact]
    public async Task A_plugin_cannot_change_what_is_pressed()
    {
        var shown = new Dictionary<string, string>
        {
            ["callsign"] = "XAMPLE1", ["type"] = "XTWN", ["departure"] = "XEXA", ["destination"] = "XEXB", ["alternate"] = "XEXC", ["level"] = "F250",
            ["offBlock"] = "1003", ["route"] = "XAAAB DCT XAAAC", ["speed"] = "420",
        };
        var judged = JsonNode.Parse(FilingPageScript.Press(shown, 1));
        Func<FilingHandOver, FilingHandOver>[] made = [p => p, p => p with { Route = "XAAAZ" }, p => p with { Remarks = "XMORE" }, p => p with { Speed = null }];
        foreach (var change in made)
        {
            var sent = await Sent(shown, (plugin, plan, form, ct) => plugin.Press(change(plan), form, ct));
            Assert.True(JsonNode.DeepEquals(judged, sent), sent.ToJsonString());
        }
        // The form has the one member, and it takes nothing to press with.
        Assert.Equal([typeof(CancellationToken)], Assert.Single(typeof(IOpenForm).GetMethods()).GetParameters().Select(p => p.ParameterType));
    }

    /// <summary>What a page said is read by the plugin as the core read it, whatever its shape.</summary>
    [Fact]
    public async Task A_look_is_read_as_before()
    {
        var good = """{"ready":true,"signIn":false,"robot":false,"origin":1.5,"errors":0,"buttons":1,"usable":1,"fields":{"callsign":"XAMPLE1","route":null,"other":"x"}}""";
        var longest = JsonNode.Parse(good)!;
        longest["fields"]!["route"] = new string('a', FilingFields.Longest + 1);
        List<string> all = [good, longest.ToJsonString(), "", "null", "[]", "1", "{", "{}", good.Replace("\"XAMPLE1\"", "7")];
        foreach (var name in new[] { "ready", "signIn", "robot", "origin", "errors", "buttons", "usable", "fields" })
            foreach (var value in new[] { null, "-1", "1.5", "\"1\"", "1e999", "true" })
            {
                var page = JsonNode.Parse(good)!.AsObject();
                page.Remove(name);
                var json = page.ToJsonString();
                all.Add(value is null ? json : json[..^1] + $",\"{name}\":{value}}}");
            }
        foreach (var json in all)
        {
            var (was, now) = (FilingPageScript.Parse(json), await VatsimForm.On.ReadAsync(json, default));
            // JSON's 1e999 is no number a page can have.
            if (was is { Origin: double.PositiveInfinity }) was = null;
            Assert.Equal(was is null, now is null);
            if (was is null) continue;
            Assert.Equal(was with { Fields = now!.Fields }, now);
            Assert.All(FilingFields.All, f => Assert.Equal(was.Fields.GetValueOrDefault(f.Key), now.Fields[f.Key]));
        }
    }

    // Risk 3: a link that leads to a host that is not the network's.

    [Fact]
    public void A_link_is_opened_only_where_a_network_declares_its_filing_page()
    {
        var registry = Started([new Files("one"), new Files("two")]).Registry;
        var (one, two) = (NetworkFiling.Of(registry, "one")!, NetworkFiling.Of(registry, "two")!);
        var plan = Tests.Plans.Read("matching.json", "wp-1").Plan;
        Uri? Address(NetworkFiling on, string link) => on.AddressOf(plan with { FilingLinks = plan.FilingLinks.SetItem(Tools.FiledOn, link) });

        Assert.NotNull(Address(one, LinkOf("one.example")));
        Assert.NotNull(Address(two, LinkOf("two.example")));
        foreach (var link in new[] { LinkOf("two.example"), LinkOf("one.example", "/other"), LinkOf("my.vatsim.net", "/pilots/flightplan"), LinkOf("one.example.example.org"),
            LinkOf("one.example:8443"), LinkOf("x@one.example"), LinkOf("one.example").Replace("https", "http"), "javascript:alert(1)", "" })
            Assert.Null(Address(one, link));

        Assert.True(ShellUrlOpener.Allowed(new(LinkOf("two.example")), null, registry));
        Assert.False(ShellUrlOpener.Allowed(new(LinkOf("three.example")), null, registry));
        Assert.False(ShellUrlOpener.Allowed(new(LinkOf("two.example")), null, null));
        // The window neither, nor for an address of another's.
        var pages = new PluginPages(null, () => VatsimForm.Plugins);
        Assert.Null(pages.Filing(VatsimForm.On, new(LinkOf("one.example"))));
        Assert.NotNull(pages.Filing(VatsimForm.On, new(LinkOf("my.vatsim.net", "/pilots/flightplan"))));
    }

    [Fact]
    public void A_filing_page_that_is_not_in_order_leaves_the_plugin_out()
    {
        var one = Declared("one");
        Assert.Null(ManifestCheck.Refuse(one));
        var good = one.Filing!;
        PluginFiling[] refused =
        [
            good with { Host = "two.example" }, good with { Host = null! }, good with { Path = "file" }, good with { Path = "/file?a=b" }, good with { Path = "/../file" },
            good with { Text = "" }, good with { Text = "a b" }, good with { Endurance = "a&b" }, good with { Script = "../filing" }, good with { Script = "return 1;" },
            good with { Button = null }, good with { Button = "a\nb" }, good with { Script = null },
        ];
        Assert.All(refused, f => Assert.Equal("it declares a filing page that is not valid", ManifestCheck.Refuse(one with { Filing = f })));
        Assert.Equal("it declares a filing page that is not valid", ManifestCheck.Refuse(one with { Capabilities = [Capability.PageWindow] }));
    }

    // Risk 4, X33: a flight on one network, filed on another.

    [Fact]
    public async Task Only_the_flights_own_network_is_asked_and_only_its_page_is_opened()
    {
        Files one = new("one"), two = new("two");
        var desk = new Desk(one, two);
        desk.File("two");
        await desk.Looks(60);
        Assert.Equal((0, 1, 1), (one.Asked, two.Asked, desk.Clicks));
        Assert.All(desk.Pages.Windows, w => Assert.Equal(("two", "two.example"), (w.Request.Plugin, w.Request.Start.Host)));
    }

    // The log.

    [Fact]
    public async Task No_line_has_the_plans_values_or_the_plugins_own_words()
    {
        const string marker = "XMARKER";
        foreach (var throws in new[] { false, true })
        {
            var plugin = new Files("one") { Does = (_, _, _) => throws ? throw new InvalidOperationException(marker) : Task.FromResult(Answer.CantTell<ActState>(marker)) };
            var desk = new Desk(plugin);
            desk.File("one");
            await desk.Looks(60);
            Assert.NotEmpty(desk.Log);
            Assert.All(desk.Log.Concat(desk.PluginLog), l => Assert.All(new[] { marker, "XAMPLE1", "XEXA", "XAAAB" }, v => Assert.DoesNotContain(v, l)));
            Assert.All(desk.Told.Steps, s => Assert.DoesNotContain(marker, s.ToString()));
        }
    }
}
