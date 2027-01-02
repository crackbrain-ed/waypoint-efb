using System.Collections.Concurrent;
using System.Net;
using WayPoint.App;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Events;
using WayPoint.Core.Outside;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Tests.Plugins;

/// <summary>K22.4: an airline that is asked by calls runs through the same core as one with pages, and no window is opened for it.</summary>
public sealed class ExampleAirTests
{
    private static readonly BookingSite Site = BookingSite.For(AirlineSite.Parse("airline.example")!);

    private sealed class Outside : HttpMessageHandler
    {
        public Dictionary<string, string> Says { get; } = new()
        {
            ["/place"] = "XEXA",
            ["/flights/XEXA"] = "XAMPLE1|XEXA|XEXB|XTWN+XJET|2020-01-02T10:05Z\nXAMPLE2|XEXA|XEXC|XTWN|",
            ["/aircraft/XAMPLE1"] = "X-EXMP|Example type|\nX-EXMQ|Example type|taken",
            ["/events"] = $"7|Invented evening|2020-01-02T18:00Z|2020-01-02T21:00Z|XEXA+nowhere|example net|https://{ExampleAir.Links}/e/7\n"
                + "8|Another|||XEXB|Another Net|https://elsewhere.example/e/8",
        };
        public HttpStatusCode Status = HttpStatusCode.OK;
        public bool Lost;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (Lost) throw new HttpRequestException("no route");
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Says[request.RequestUri!.AbsolutePath]) });
        }
    }

    private sealed class Air
    {
        public readonly Outside Outside = new();
        public readonly ScriptedPages Windows = new();
        public readonly ConcurrentQueue<string> Log = new();
        public readonly PluginRegistry Plugins;
        public readonly AirlineListWindow Lists;
        public readonly AirlineEventsWindow Events;
        public DateTimeOffset Day = new(2020, 1, 2, 8, 0, 0, TimeSpan.Zero);

        public Air(Func<IReadOnlyCollection<string>>? network = null)
        {
            PluginRegistry registry = null!;
            var pages = new PluginPages(Windows, () => registry) { PilotsHost = _ => "airline.example" };
            Func<IPlugin>[] all = [() => new ExampleAir()];
            registry = Plugins = Registries.Start(all, Log.Enqueue, Services.HostParts(new FixtureLoopback("none", () => TimeSpan.Zero), PluginPc.Invented("none", _ => null),
                PluginOutside.Through(new HttpClient(Outside), new(all.Select(p => p().Manifest)), "1.2").WithKeys(_ => SecretKey.Parse(AirlineKeyTests.Token)), pages), scenarios: Registries.With(airline: "exampleair"));
            Lists = new(Windows, TimeProvider.System, at => pages.Airline(at.Start), Log.Enqueue, () => Day);
            Events = new(Windows, TimeProvider.System, at => pages.Airline(at.Start), Log.Enqueue, network: network ?? (() => ["Example Net"]));
        }

        public static async Task Until(Func<bool> over)
        {
            var until = DateTime.UtcNow + Support.Hung;
            for (; !over(); await Task.Delay(10)) Assert.True(DateTime.UtcNow < until);
        }

        public async Task<AirlineListsView> Read()
        {
            Lists.Read(Site, again: true);
            await Until(() => !Lists.Busy);
            return Lists.View;
        }
    }

    [Fact]
    public async Task The_place_the_flights_the_aircraft_and_the_events_are_read_without_a_window()
    {
        var air = new Air();
        var view = await air.Read();
        Assert.Equal((ListsAt.Ready, "XEXA", false), (view.At, view.From, view.Cut));
        var row = view.Flights[0];
        Assert.Equal(("XEXA", "XEXB", "XAMPLE1", "10:05", true), (row.From, row.To, row.Callsign, row.Departs, row.Today));
        Assert.Equal(["XTWN", "XJET"], row.Types);
        // Without a time nothing of the day is said.
        Assert.Equal((null, null), (view.Flights[1].Departs, view.Flights[1].Today));
        // The next day it is the same flight, of yesterday.
        air.Day = air.Day.AddDays(1);
        Assert.Equal((row.ScheduledAt, false, null), (air.Lists.View.Flights[0].ScheduledAt, air.Lists.View.Flights[0].Today, air.Lists.View.Flights[1].Today));
        air.Day = air.Day.AddDays(-1);

        air.Lists.ReadAircraft(Site, new(row.To, row.Callsign, row.Departs));
        await Air.Until(() => !air.Lists.Busy);
        Assert.Equal([new("X-EXMP", "Example type", false), new("X-EXMQ", "Example type", true)], air.Lists.View.Fleet!.Aircraft);

        Assert.Null(air.Events.Read(Site));
        await Air.Until(() => !air.Events.Busy);
        var events = air.Events.View;
        Assert.Equal((EventsAt.Ready, 2), (events.At, events.Events.Count));
        Assert.Equal(("7", true, $"https://{ExampleAir.Links}/e/7"), (events.Events[0].Id, events.Events[0].NetworkRequired, events.Events[0].Link));
        Assert.Equal(["XEXA"], events.Events[0].Airports);
        // Another network's, and a link to a host nobody declared.
        Assert.Equal((false, null), (events.Events[1].NetworkRequired, events.Events[1].Link));

        Assert.Empty(air.Windows.Windows);
        // One airline to an account: there is none to switch to, and no window to show.
        AirlineSwitchAt? over = null;
        air.Lists.Switch(Site, "901", over: at => over = at);
        Assert.Equal((AirlineSwitchAt.NotListed, false), (over, air.Lists.Show()));
        Assert.All(air.Log, line => Assert.DoesNotMatch("XEX|XAMPLE|X-EXM|airline\\.example|Invented", line));
        // No part of it reads pages, books, moves the pilot or sends a plan.
        Assert.False((object)new ExampleAir() is IAirlinePages or IAct);
    }

    [Theory]
    [InlineData("lost", ListsAt.NoAnswer)]
    [InlineData("broken", ListsAt.Unreadable)]
    [InlineData("/place", ListsAt.Unreadable)]
    [InlineData("/flights/XEXA", ListsAt.Unreadable)]
    [InlineData("another airport's", ListsAt.Unreadable)]
    public async Task What_can_t_be_told_is_never_an_empty_list_and_what_was_read_stays(string wrong, ListsAt at)
    {
        var fresh = new Air();
        Break(fresh);
        Assert.Equal((at, null), ((await fresh.Read()).At, fresh.Lists.View.ReadAt));

        var air = new Air();
        await air.Read();
        Break(air);
        var view = await air.Read();
        Assert.Equal((at, 2), (view.At, view.Flights.Count));
        Assert.All(air.Log, line => Assert.DoesNotMatch("XEX|XAMPLE|no route|nonsense", line));

        void Break(Air a)
        {
            if (wrong == "lost") a.Outside.Lost = true;
            else if (wrong == "broken") a.Outside.Status = HttpStatusCode.BadGateway;
            else if (wrong == "another airport's") a.Outside.Says["/flights/XEXA"] = "XAMPLE1|XEXC|XEXB|XTWN|";
            else a.Outside.Says[wrong] = "nonsense";
        }
    }

    [Fact]
    public async Task No_flights_is_an_answer_and_one_bad_row_takes_none_of_the_others_away()
    {
        var air = new Air();
        air.Outside.Says["/flights/XEXA"] = "";
        var view = await air.Read();
        Assert.Equal((ListsAt.Ready, 0), (view.At, view.Flights.Count));
        air.Outside.Says["/flights/XEXA"] = "XAMPLE1|XEXA|<b>|XTWN|\nXAMPLE2|XEXA|XEXC|XTWN|";
        view = await air.Read();
        Assert.Equal((ListsAt.Ready, "XAMPLE2"), (view.At, Assert.Single(view.Flights).Callsign));
    }

    /// <summary>What the airline says is kept as it is: an event read while the network could not say its names is not one for every network.</summary>
    [Fact]
    public async Task The_network_of_an_event_is_compared_when_it_is_shown()
    {
        IReadOnlyCollection<string> names = [];
        var air = new Air(() => names);
        air.Events.Read(Site);
        await Air.Until(() => !air.Events.Busy);
        (bool, string) First() => (air.Events.View.Events[0].NetworkRequired, air.Events.View.Events[0].Networks.Single());
        Assert.Equal((false, "example net"), First());
        names = ["Example Net"];
        Assert.Equal((true, "example net"), First());
        Assert.False(air.Events.View.Events[1].NetworkRequired);
    }

    [Fact]
    public async Task An_event_s_name_holds_no_control_characters_and_one_that_ends_before_it_starts_is_left_out()
    {
        var air = new Air();
        const string flag = "\ud83c\udff4\u200d\u2620\ufe0f";
        air.Outside.Says["/events"] = $"1|In\u0007ven\u001b[31mted\u0085 {flag}|||XEXA|||\n2|Back in time|2020-01-02T21:00Z|2020-01-02T18:00Z|XEXA|||\n3|\u0007\u0001|||XEXA|||\n"
            + "4|A moment|2020-01-02T21:00Z|2020-01-02T21:00Z|XEXA|||\n5|No start||2020-01-02T21:00Z|XEXA|||";
        air.Events.Read(Site);
        await Air.Until(() => !air.Events.Busy);
        Assert.Equal([$"Inven[31mted {flag}", "A moment", "No start"], air.Events.View.Events.Select(e => e.Name));

        // When none is left there is no empty list.
        air = new Air();
        air.Outside.Says["/events"] = "2|Back in time|2020-01-02T21:00Z|2020-01-02T18:00Z|XEXA|||";
        air.Events.Read(Site);
        await Air.Until(() => !air.Events.Busy);
        Assert.Equal((EventsAt.Unreadable, null), (air.Events.View.At, air.Events.View.ReadAt));
    }

    [Fact]
    public void An_event_s_link_opens_on_the_saved_site_and_on_the_hosts_the_airline_in_use_declares_alone()
    {
        var saved = AirlineSite.Parse("va.example.com")!;
        const string own = $"https://{ExampleAir.Links}/e/7";
        var example = new Air().Plugins;
        Assert.Equal(own, PcLinks.Check(PcLinks.AirlineEvent, own, saved, example)?.AbsoluteUri);
        foreach (var no in new[] { $"https://{ExampleAir.Host}/e/7", $"https://{ExampleAir.Links}.example.com/e/7", $"http://{ExampleAir.Links}/e/7",
            $"https://name@{ExampleAir.Links}/e/7", "https://elsewhere.example/" })
            Assert.Null(PcLinks.Check(PcLinks.AirlineEvent, no, saved, example));
        // The built-in airline declares none: the saved site is all there is, as before.
        var real = Support.BuiltIns();
        Assert.Empty(real.Find("vamsys")!.Manifest!.LinkHosts);
        Assert.NotNull(PcLinks.Check(PcLinks.AirlineEvent, "https://va.example.com/phoenix/events/1", saved, real));
        foreach (var no in new[] { own, "https://vamsys.io/x", "https://my.vatsim.net/x", "https://fr24api.flightradar24.com/x", "https://sub.va.example.com/x" })
            Assert.Null(PcLinks.Check(PcLinks.AirlineEvent, no, saved, real));
        // Of two airlines the one in use counts.
        var both = Registries.Start([() => new WayPoint.Plugins.Vamsys.VamsysPlugin(), () => new ExampleAir()], _ => { });
        Assert.Null(PcLinks.Check(PcLinks.AirlineEvent, own, saved, both));
    }
}
