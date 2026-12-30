using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;

namespace WayPoint.Tests.Net;

/// <summary>The network's site: the filings it took, and its public feed, which lags behind them.</summary>
internal sealed class NetworkStand(World world)
{
    /// <summary>The feed is made anew this often, and what it says is as old as that when it comes out.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan ToReachFeed = TimeSpan.FromSeconds(15);

    private DateTimeOffset? _stood;

    /// <summary>How much later than usual a filing shows, in the feed and in the list.</summary>
    public TimeSpan Late { get; set; }

    /// <summary>From here on the feed stands still, or goes on.</summary>
    public void Stands(bool still) => _stood = still ? Stamp : null;

    private Filing? Filed => world.Truth.Filings.LastOrDefault();

    public void Set(string id)
    {
        var filings = world.Truth.Filings;
        if (id is "none" or "pressed") filings.Clear();
        var settled = world.Now.AddMinutes(-2);
        if (id is "filed" or "stillConnected") filings.Add(new("filed.json", settled));
        if (id == "differs") filings.Add(new("filed-other-level.json", settled));
        if (id == "earlier") filings.Add(new("filed-older.json", world.Now.AddMinutes(-50)));
        if (id == "foreign") filings.Add(new("filed-other-flight.json", world.Now, InFeed: false));
        if (id == "old") filings.Add(new("filed.json", world.Now.AddHours(-5), InFeed: false));
    }

    /// <summary>The form was sent. The page says nothing of what became of it.</summary>
    public void Pressed(PageStandWindow page, bool session)
    {
        if (!session)
        {
            page.Expired = true;
            page.Request.Answered?.Invoke(419);
        }
        else world.Truth.Filings.Add(new("filed.json", world.Now, InFeed: !world.Is("filing", "pressed")));
    }

    /// <summary>The moment the feed tells of.</summary>
    public DateTimeOffset Stamp
    {
        get
        {
            var stamp = new DateTimeOffset((world.Now - Every).Ticks / Every.Ticks * Every.Ticks, TimeSpan.Zero);
            return _stood ?? stamp;
        }
    }

    public (HttpStatusCode, string)? Says(Uri to)
    {
        if (world.Is("network", "down")) return (HttpStatusCode.ServiceUnavailable, "");
        if (world.Is("network", "limited")) return (HttpStatusCode.Forbidden, "");
        if (to.Host == "api.vatsim.net") return (HttpStatusCode.OK, Filings());
        return to.AbsolutePath.EndsWith("vatsim-data.json", StringComparison.Ordinal) ? (HttpStatusCode.OK, Feed()) : null;
    }

    /// <summary>The same plan stands in the list more than once.</summary>
    private string Filings()
    {
        var all = new JsonArray();
        foreach (var filing in world.Truth.Filings.Where(f => (f.InFeed || !world.Is("filing", "pressed")) && f.At + Late <= world.Now))
            for (var twice = 0; twice < 2; twice++)
            {
                var one = JsonNode.Parse(PinnedWeb.Read("vatsim", filing.File))![0]!.DeepClone();
                (one["id"], one["filed"]) = (all.Count + 1, Time(filing.At));
                foreach (var (name, value) in Besides()) one[name] ??= value?.DeepClone();
                all.Add(one);
            }
        return all.ToJsonString();
    }

    /// <summary>What a filing holds beside what is compared.</summary>
    private static JsonObject Besides() => JsonNode.Parse("""
        {"connection_id":0,"assignedsquawk":"","deptime":"1003","hrsenroute":"0","minenroute":"35","hrsfuel":"2","minsfuel":"10","rmks":"INVENTED"}
        """)!.AsObject();

    private string Feed()
    {
        var stamp = Stamp;
        var filed = Filed is { InFeed: true } f && f.At + ToReachFeed + Late <= stamp ? Filed : null;
        var online = world.Client.Online(stamp);
        var file = world.Is("client", "taken") ? "taken.json"
            : world.Is("filing", "stillConnected") || online is { } other && other.Callsign != ClientStand.Callsign ? "connected-other-callsign.json"
            : online is not null ? world.Is("away", "planGone") ? "connected-no-plan.json" : world.Is("away", "planChanged") ? "connected-other-plan.json" : filed is null ? "connected-no-plan.json" : "connected.json"
            : filed is not null ? "feed-filed.json" : "feed-none.json";
        var feed = JsonNode.Parse(PinnedWeb.Read("vatsim", file))!;
        feed["general"]!["update_timestamp"] = Time(stamp);
        if (online is { } on)
            foreach (var own in feed["pilots"]!.AsArray().Where(p => p!["cid"]!.GetValue<int>() == 9000001)) own!["logon_time"] = Time(on.Logon);
        // The one that covers the way between the airports is there only for a pilot who comes back to it.
        if (!world.Is("away", "covered")) feed["controllers"]!.AsArray().RemoveAll(c => c!["callsign"]!.GetValue<string>() == "SUEO_FSS");
        else if (!feed["controllers"]!.AsArray().Any(c => c!["callsign"]!.GetValue<string>() == "SUEO_FSS"))
            feed["controllers"]!.AsArray().Add(JsonNode.Parse("""{ "cid": 9000006, "callsign": "SUEO_FSS", "frequency": "126.700", "facility": 1 }"""));
        foreach (var plan in feed["prefiles"]!.AsArray().Concat(feed["pilots"]!.AsArray()).Where(p => filed is not null && p!["cid"]!.GetValue<int>() == 9000001))
        {
            plan!["last_updated"] = Time(filed!.At);
            if (plan["flight_plan"] is JsonObject said) said["altitude"] = JsonNode.Parse(PinnedWeb.Read("vatsim", filed.File))![0]!["altitude"]!.GetValue<string>();
        }
        return feed.ToJsonString();
    }

    private static string Time(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
}
