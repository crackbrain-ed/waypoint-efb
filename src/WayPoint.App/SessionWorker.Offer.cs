using Microsoft.AspNetCore.Http;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Outside;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using static WayPoint.App.CommandAnswers;
using static WayPoint.App.WebServer;

namespace WayPoint.App;

/// <summary>Looking for a plan at the planner, from Fly: one press is one read. Nothing looks by itself.</summary>
public sealed partial class SessionWorker
{
    private PlannerId? _lookedFor;
    private Task? _look;

    /// <summary>After each work item: a plan looked up for another pilot is not shown.</summary>
    private void ForgetLook()
    {
        if (_plans is not { } plans || _lookedFor is not { } id || (plans.Setup.Of(plans.Setup.Pilots.Planner).Pilot == id && !KeptOut(plans.Setup.Pilots.Planner))) return;
        _lookedFor = null;
        _session.PlanLooked(null, null);
    }

    /// <summary>What a press that reads again must not come between: a booking, a filing or a jumpseat at work.</summary>
    private CommandResult AtWork(FlightSession session) => Jumpseating ? CommandResult.Jumpseating
        : !session.CanStart && _plans?.Booking is { Busy: true, WaitsForSite: false } ? CommandResult.BookingBusy
        : _plans?.Filing?.Busy == true ? CommandResult.FilingBusy : CommandResult.Ok;

    public Task<CommandResult> AtWorkAsync() => Command<CommandResult>((s, _) => AtWork(s));

    /// <summary>
    /// Whether the end of wayPoint would cut something: a flight or what still belongs to it, or a job at the airline or the network, at
    /// work or waiting, or an update that is being fetched.
    /// A flight that only waits for the pilot's answer at its end is none: the exit asks about it. The airline's window without a flight is one, and so is the reading that says what a jumpseat did.
    /// </summary>
    public Task<bool> UnderWayAsync() => Command((s, _) => (s.FlightUnderWay && !s.EndAsksPilot) || s.Disconnecting || Jumpseating || _hub.Update?.State == Core.Updates.UpdateState.Installing || (_plans is { } plans
        && (plans.Booking?.Busy == true || plans.Filing?.Busy == true
            || (plans.Lists is { } lists && (lists.Switching || (_pressed is not null && lists.Busy))))));

    /// <summary>
    /// Why the planner can't be asked for the flight's plan now. A short gap is waited out. A planner that is switched off holds nothing
    /// back: it is not asked, and the press is the pilot's own word.
    /// </summary>
    public OutsideHold? PlanHeld => _plans is { } plans && !KeptOut(_session.PlannerId) ? plans.Outside?.Until(plans.Reader.SiteOf(_session.PlannerId)) : null;

    /// <returns>Held: why the planner can't be asked now and from when it can. Nothing was read, and what was read stays.</returns>
    public async Task<(CommandResult Result, Snapshot Snapshot, OutsideHold? Held)> CheckPlanAsync()
    {
        OutsideHold? held = null;
        var (result, snapshot) = await Command((s, _) => CheckPlan(s, out held));
        return (result, snapshot, held);
    }

    private CommandResult CheckPlan(FlightSession s, out OutsideHold? held)
    {
        held = null;
        if (_plans is not { } plans || plans.Setup.Of(plans.Setup.Pilots.Planner).Pilot is not { } id) return CommandResult.SetupNeeded;
        if (!s.CanStart) return CommandResult.FlightOpen;
        // A press while the last one is being answered is that press.
        if (_look is { IsCompleted: false }) return CommandResult.Ok;
        if (AtWork(s) is var busy and not CommandResult.Ok) return busy;
        if (KeptOut(plans.Setup.Pilots.Planner))
        {
            held = OutsideHold.NotDeclared(plans.Clock.GetUtcNow());
            return CommandResult.ReadRefused;
        }
        held = plans.Outside?.Until(plans.Reader.SiteOf(plans.Setup.Pilots.Planner), pressed: true);
        if (held is not null) return CommandResult.ReadRefused;
        _lookedFor = id;
        s.PlanLooked(new("checking", null), null);
        _look = Task.Run(async () =>
        {
            try
            {
                var read = await plans.Reader.LookAsync(id, _stop.Token);
                _work.Writer.TryWrite((session, now) =>
                {
                    // Another pilot was saved meanwhile: the look is not theirs.
                    if (_lookedFor != id) return;
                    var plan = (read as PlanAnswer.Got)?.Plan;
                    session.PlanAnswered(read, now);
                    session.PlanLooked(new(plan is null ? "failed" : "found", read.Problem(plans.Reader.Planner), plan is null ? null : plans.Clock.GetUtcNow()), plan);
                });
            }
            catch (OperationCanceledException) { }
        });
        return CommandResult.Ok;
    }
}

/// <summary>Behind the paths the planner's plugin declares.</summary>
internal static class PlannerRoutes
{
    private sealed record ProfilesBody(string? Type, string? Registration);
    private sealed record IdentityBody(string? Value, string? From, string? Version);

    public static IEnumerable<CoreRoute> Of(WebServer.WebParts parts)
    {
        foreach (var planner in parts.Plugins?.Filling<IPlanSource>() ?? [])
            foreach (var route in Of(parts, planner.Plugin.Manifest!)) yield return route;
    }

    private static IEnumerable<CoreRoute> Of(WebServer.WebParts parts, PluginManifest planner)
    {
        var id = planner.Id;
        var worker = parts.Worker;
        yield return new(id, "profiles", RouteMethod.Get, async (string? type, string? registration) =>
            FlightPick.ParseType(type) is { } known
                ? Results.Json(await worker.ProfilesAsync(known, FlightPick.ParseRegistration(registration)), Snapshot.Json)
                : Refusal(CommandResult.BadType));
        // The same, read again at the planner because the pilot pressed.
        yield return new(id, "readProfiles", RouteMethod.Post, async (ProfilesBody? body) =>
            FlightPick.ParseType(body?.Type) is not { } known ? Refusal(CommandResult.BadType)
                : await worker.ReadProfilesAsync(known, FlightPick.ParseRegistration(body!.Registration)) switch
                {
                    ({ } view, _, _) => Results.Json(view, Snapshot.Json),
                    (_, _, { } held) => TooEarly(held),
                    (_, CommandResult.ReadRefused, _) => Failure(409, "profiles-not-read", $"{parts.Plugins?.Find(id)?.Called ?? planner.Name}'s profiles were not read."),
                    var (_, refused, _) => Refusal(refused),
                });
        if (parts.Setup is not { } setup) yield break;
        IResult Told(SetupResult result) => SetupAnswers.Told(setup, parts.Apps, result, planner);
        yield return new(id, "identity", RouteMethod.Post, async (HttpRequest request) =>
        {
            var body = await Body<IdentityBody>(request);
            if (body?.Value is not { } value || body.From is not ("firstRun" or "connections")) return Told(SetupResult.BadIdentifier);
            var reason = body.From == "firstRun" ? ReadReason.FirstRunProof : ReadReason.ConnectionsSave;
            return Told(await setup.PilotAsync(planner, value, body.Version, reason, CancellationToken.None));
        }) { Field = "value", With = System.Collections.Immutable.ImmutableDictionary<string, string>.Empty.Add("from", "connections") };
        yield return new(id, "skip", RouteMethod.Post, async (HttpRequest request) =>
            await SetupAnswers.Applied(parts, setup, await setup.SkipPilotAsync(planner, (await Body<SkipBody>(request))?.Version))) { Saves = true };
        yield return new(id, "makePlan", RouteMethod.Post, SetupAnswers.Switch(parts, setup, (on, shown) => setup.SwitchAsync(planner, SettingUse.MakePlan, on, shown))) { Field = "on" };
        yield return new(id, "browser", RouteMethod.Post, SetupAnswers.Switch(parts, setup, (on, shown) => setup.SwitchAsync(planner, SettingUse.InBrowser, on, shown))) { Field = "on" };
    }
}
