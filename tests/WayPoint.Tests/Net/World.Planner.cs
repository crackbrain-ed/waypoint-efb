using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;

namespace WayPoint.Tests.Net;

/// <summary>The planner: the plans it holds for the pilot, and what it answers when it is asked for one.</summary>
internal sealed class PlannerStand(World world)
{
    /// <summary>The airline's plan of a new booking comes so long after it.</summary>
    public const int AfterBooking = 15;
    private const int ToMake = 5;

    private int _numbers = 900000010;

    public MadePlan? Latest => world.Truth.Plans.LastOrDefault();

    public void Set(string id)
    {
        var booking = world.Airline.Open is [.., var held] ? held : null;
        var tag = $"vamsys-{booking?.Number ?? "900001"}";
        switch (id)
        {
            case "none": world.Truth.Plans.Clear(); break;
            case "other": Make("differs.json", tag); break;
            case "old": Make("older.json", "example-older", world.Now.AddHours(-16)); break;
            case "new": Make("vamsys.json", tag); break;
            case "unproven": Make("vamsys.json", "vamsys-900777"); break;
            case "linked":
                Make("vamsys.json", "vamsys-900777");
                (booking ?? world.Airline.Book("XEXA", "XEXB")).Plan = Latest!.RequestId;
                break;
            case "late":
                Make("older.json", "example-older", world.Now.AddHours(-16));
                if (booking is not null) Booked(booking);
                break;
            case "newer":
                Make("vamsys.json", tag);
                Make("made-again.json", tag);
                break;
            case "keptUnread": world.Pc.SpoilPlans(); break;
        }
    }

    private void Make(string file, string staticId, DateTimeOffset? at = null, string? from = null, string? to = null) =>
        world.Truth.Plans.Add(new($"{++_numbers}", staticId, file, at ?? world.Now, from, to));

    /// <summary>The airline makes the plan of a booking by itself.</summary>
    public void Booked(Booking booking) =>
        world.After(AfterBooking, () => { lock (world.Gate) if (!booking.Gone) Make("vamsys.json", $"vamsys-{booking.Number}", from: booking.From, to: booking.To); });

    /// <summary>Its form was sent.</summary>
    public void Pressed(PageStandWindow page)
    {
        if (!page.Sends()) return;
        var (tag, from, to) = (page.Field("static_id") ?? "", page.Field("orig"), page.Field("dest"));
        world.After(ToMake, () =>
        {
            lock (world.Gate) Make("matching.json", tag, from: from, to: to);
            page.Load(new(page.Address, "/briefing/latest"));
        });
    }

    /// <summary>What a plan holds beside what its fixture says.</summary>
    private static JsonObject Besides() => JsonNode.Parse("""
        {"params":{"sequence_id":"example"},"aircraft":{"name":"Example Twinjet"},"atc":{"flightplan_text":"INVENTED","route":"XAAAB DCT XAAAC XAAAD XAAAE"},
        "fuel":{"extra":"0","taxi":"200"},"prefile":{"ivao":{"link":"https://example.org/"}},
        "times":{"sched_off":"2026-01-10T10:10:00Z","sched_on":"2026-01-10T10:45:00Z"},
        "weights":{"cargo":"1000","payload":"11000","est_zfw":"50000","est_tow":"56300","est_ldw":"53400"}}
        """)!.AsObject();

    public (HttpStatusCode, string)? Says(Uri to)
    {
        if (world.Is("plan", "down") || world.Is("planner", "down")) throw new TaskCanceledException("no answer", new TimeoutException());
        if (to.AbsolutePath.Contains("airframes", StringComparison.Ordinal)) return (HttpStatusCode.OK, PinnedWeb.Read("simbrief", "airframes.json"));
        var asked = System.Web.HttpUtility.ParseQueryString(to.Query)["static_id"];
        if (Latest is not { } plan) return (HttpStatusCode.BadRequest, PinnedWeb.Read("simbrief", "unknown-user.json"));
        if (asked is not null && asked != plan.StaticId) return (HttpStatusCode.BadRequest, PinnedWeb.Read("simbrief", "unknown-id.json"));
        var body = JsonNode.Parse(PinnedWeb.Read("simbrief", plan.File))!;
        (body["params"]!["request_id"], body["params"]!["static_id"]) = (plan.RequestId, plan.StaticId);
        body["params"]!["time_generated"] = plan.At.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        if (plan.From is { } from) body["origin"]!["icao_code"] = from;
        if (plan.To is { } dest) body["destination"]!["icao_code"] = dest;
        foreach (var (part, more) in Besides())
            foreach (var (name, value) in more!.AsObject()) body[part]![name] ??= value!.DeepClone();
        return (HttpStatusCode.OK, body.ToJsonString());
    }
}
