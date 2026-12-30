using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;

namespace WayPoint.Tests.Net;

/// <summary>What a pilot can press on the page of a core as it stands now.</summary>
/// <param name="Word">Its name in the ledger.</param>
internal sealed record Offer(string Word, string Path, object? Body = null);

/// <summary>The pilot at a core's page. It presses what the state offers and nothing else.</summary>
internal static class PilotHand
{
    /// <summary>The presses of the question before a flight, by their words.</summary>
    private static readonly Dictionary<string, FoundPress> Presses = new()
    {
        [Words.FlyBooking] = FoundPress.FlyBooking, [Words.ItsPlan] = FoundPress.ItsPlan, [Words.NotItsPlan] = FoundPress.NotItsPlan, [Words.AnotherFlight] = FoundPress.AnotherFlight,
        [Words.OpenBookings] = FoundPress.OpenBookings, [Words.LookAgain] = FoundPress.LookAgain, [Words.GoOn] = FoundPress.GoOn,
    };

    /// <returns>Null: the state does not offer it.</returns>
    public static Offer? Find(World world, Snapshot state, string word, IReadOnlyDictionary<string, string> values)
    {
        string? Of(string key) => values.GetValueOrDefault(key);
        if (word.Equals(Words.Dispatch, StringComparison.OrdinalIgnoreCase))
            return state.Flight is { Status: FlightStatus.Open, Start: not null } or { Status: FlightStatus.Interrupted } ? null
                : new(Words.Dispatch, "/api/flights", new { scenario = world.Pc.Scenario, from = Of("from"), to = Of("to"), registration = Of("registration") ?? AirlineStand.Aircraft, aircraftType = Of("type") ?? "XTWN", callsign = Of("callsign"), departureTime = Of("departs") ?? "10:05", asks = true });
        if (word == Words.TakeOver) return state.Hand == "other" ? new(word, "/api/hand") : null;
        // The page says it by itself when the pilot comes back to it.
        if (word == Words.InFront) return state.Found is null ? null : new(word, "/api/found/back");
        if (Presses.TryGetValue(word, out var press))
            return state.Found?.Rows.FirstOrDefault(r => r.Main == press || r.Links.Contains(press)) is not { } row ? null : press switch
            {
                FoundPress.FlyBooking => new(word, "/api/found/fly", new { scenario = world.Pc.Scenario, from = row.From, to = row.To }),
                FoundPress.ItsPlan => new(word, "/api/found/fly", new { scenario = world.Pc.Scenario, plan = row.Plan?.Id, from = row.From, to = row.To }),
                FoundPress.NotItsPlan => new(word, "/api/found/not-its-plan", new { plan = row.Plan?.Id }),
                FoundPress.AnotherFlight => new(word, "/api/found/other"),
                FoundPress.OpenBookings => new(word, "/api/airline/open"),
                FoundPress.LookAgain => new(word, "/api/found/look"),
                _ => new(word, "/api/found/go-on"),
            };
        if (word == Words.KeepOpen) return state.Closing is { State: "countdown", Round: var closing } ? new(word, "/api/closing/keep", new { round = closing }) : null;
        if (word == Words.SignIn && Of("site") is null && state.Found?.Rows.Any(r => r.Main == FoundPress.SignIn || r.Links.Contains(FoundPress.SignIn)) == true) return new(word, "/api/found/sign-in");
        if (word == Words.SignIn && Of("site") is null) return SignIn(state);
        if (word == Words.SignIn) return Of("site") is { } site && state.Sessions?.ContainsKey(site) == true ? new(word, $"/api/sessions/{site}/sign-in") : null;
        if (word == Words.Restore) return state.Backup is { State: "damaged", At: { } copy } ? new(word, "/api/backup/use", new { at = copy }) : null;
        if (word == Words.Reset) return state.Flight is null ? new(word, "") : null;
        if (state.Flight is not { } flight) return null;
        var at = $"/api/flights/{flight.Id}";
        var asks = Waits.Open(flight).ToList();
        AskView? Ask(AskId id) => asks.FirstOrDefault(a => a.Id == AskIds.Shown(id));
        AskView? Named() => Of("ask") is { } id ? asks.FirstOrDefault(a => a.Id == id) : asks.FirstOrDefault(a => a.State == "current");
        var shown = flight.Interruption is { } i ? new ShownQuestion(i.At, i.OnEnd, i.RecordingSince, i.KeptSince, i.KeptFlights, i.DroppedSince, i.ResumeWaits, i.ResumeSplits) : null;
        return word switch
        {
            Words.StopDispatch when flight.CanCancel => new(word, $"{at}/cancel"),
            Words.EndFlight when flight.Status == FlightStatus.Interrupted => new(word, $"{at}/end", shown),
            Words.EndFlight when flight.Status == FlightStatus.Open => new(word, $"{at}/end-now"),
            Words.Resume when flight.Status == FlightStatus.Interrupted => new(word, $"{at}/resume", shown),
            Words.Done when flight is { Status: FlightStatus.Completed, Closed: false, Report: null or { MayBeSent: false } } => new(word, $"{at}/done"),
            Words.NoReport when flight is { Status: FlightStatus.Completed, Closed: false, Report: not null } => new(word, $"{at}/done", new { without = true }),
            Words.SentIt when flight.Report is { MayBeSent: true } => new(word, $"{at}/report/sent"),
            Words.FlyOn when flight is { Status: FlightStatus.Completed, Closed: false } => new(word, $"{at}/next", new { disconnect = flight.DisconnectsOnNext }),
            Words.NotThisTime when Named() is { } ask => new(word, $"{at}/asks/{ask.Id}/skip"),
            Words.DoneIt when Named() is { CanDone: true } ask => new(word, $"{at}/asks/{ask.Id}/done"),
            Words.MadeIt when Ask(AskId.MakePlan) is not null => new(word, $"{at}/plan/read", new { reason = "made" }),
            Words.UsePlan when Ask(AskId.MakePlan)?.Offers is { } plan => new(word, $"{at}/plan/use", new { requestId = plan.RequestId }),
            Words.OpenPlan when Ask(AskId.MakePlan) is not null => new(word, $"{at}/plan/open", new { book = false }),
            Words.BookForMe when Ask(AskId.MakePlan) is not null => new(word, $"{at}/plan/open", new { book = true }),
            Words.OpenFiling or Words.FileAgain when Ask(AskId.SubmitFiling) is not null => new(word, $"{at}/filing/open", new { site = false }),
            Words.StartRest when Ask(AskId.StartRest) is not null => new(word, $"{at}/starting/rest"),
            Words.StartAnyway when flight.Starting is { Held: true } => new(word, $"{at}/starting/anyway"),
            Words.StopDisconnect when Ask(AskId.Disconnect)?.Countdown is { Round: var round } => new(word, $"{at}/vpilot/stop", new { round }),
            _ => null,
        };
    }

    /// <summary>Where the page asks for it by itself: at a step that found the pilot signed out, or at a site.</summary>
    private static Offer? SignIn(Snapshot state)
    {
        var step = state.Flight is { } flight ? Waits.Open(flight).FirstOrDefault(a => a.Activity?.At == "signedOut") : null;
        if (step?.Id == AskIds.Shown(AskId.SubmitFiling)) return new(Words.SignIn, $"/api/flights/{state.Flight!.Id}/filing/open", new { site = false });
        if (step?.Id == AskIds.Shown(AskId.MakePlan)) return new(Words.SignIn, $"/api/flights/{state.Flight!.Id}/plan/open", new { book = false });
        return state.Sessions?.FirstOrDefault(s => s.Value == "signedOut").Key is { } site ? new(Words.SignIn, $"/api/sessions/{site}/sign-in") : null;
    }

    /// <summary>What a pilot makes of the world who does what is asked.</summary>
    private static readonly Dictionary<string, string> Outside = new()
    {
        [AskIds.Shown(AskId.TrackerRefresh)] = "pegasus.listed", [AskIds.Shown(AskId.TrackerStart)] = "pegasus.tracking", [AskIds.Shown(AskId.TrackerComplete)] = "pegasus.sent",
        [AskIds.Shown(AskId.Connect)] = "client.connected", [AskIds.Shown(AskId.Disconnect)] = "client.disconnected",
    };

    /// <summary>What a willing or a refusing pilot does about what is asked now; null when nothing is asked of them.</summary>
    /// <param name="world">Set to what the pilot does outside wayPoint.</param>
    public static (string Word, Dictionary<string, string> Values, string? World)? Answers(World world, Snapshot state, bool willing)
    {
        if (state.Flight is not { } flight) return null;
        foreach (var site in new[] { "airline", "planner", "network" })
            if (willing && world.Is(site, "out", "expired") && Waits.All(state).Any(w => w.Pilot)) return ("", [], $"{site}.in");
        var asked = Waits.Questions(state).Select(q => q.At).ToList();
        if (asked.Contains("interruption")) return (willing ? Words.Resume : Words.EndFlight, [], null);
        if (asked.Contains("ask sim")) return willing && world.Is("msfs", "closed") ? ("", [], "msfs.loading") : null;
        if (Waits.Open(flight).FirstOrDefault(a => asked.Contains($"ask {a.Id}")) is { } ask)
        {
            // Its own words say that wayPoint will do it, though nothing else in the state does.
            if (willing && ask.Title.StartsWith("wayPoint ", StringComparison.Ordinal)) return null;
            Dictionary<string, string> its = new() { ["ask"] = ask.Id };
            if (!willing) return (Words.NotThisTime, its, null);
            // The pilot does it where it is done, and says so only if wayPoint does not see it.
            if (Outside.TryGetValue(ask.Id, out var there) && !world.Is(there.Split('.')[0], there.Split('.')[1])) return ("", [], there);
            foreach (var word in new[] { Words.UsePlan, Words.StartRest, Words.DoneIt })
                if (Find(world, state, word, its) is not null) return (word, its, null);
            return null;
        }
        if (flight is { Status: FlightStatus.Completed, Closed: false } && asked.Count == 0 && Waits.All(state).Count == 0 && !world.Sim.Up)
            return (flight.Report is null ? Words.Done : willing && flight.Report.MayBeSent ? Words.SentIt : Words.NoReport, [], null);
        return null;
    }
}
