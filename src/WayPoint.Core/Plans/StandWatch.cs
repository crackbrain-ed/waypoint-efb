using WayPoint.Core.Notifications;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;

namespace WayPoint.Core.Plans;

/// <summary>What of the loading is done, for the notification at the stand.</summary>
public enum StandReady
{
    NotYet,
    /// <summary>The boarding, and no fuelling was called.</summary>
    Boarding,
    BoardingAndFuel,
}

/// <summary>Tells before off blocks that boarding and fuelling are done, each of its two sentences once a flight. It only listens. In memory only: a restart tells nothing old.</summary>
public sealed class StandWatch(FlightAlerts alerts)
{
    /// <summary>The states jump within seconds: a service is done when it has not run again for this long.</summary>
    public static readonly TimeSpan Settled = TimeSpan.FromSeconds(10);

    private string? _flight;
    private string? _alert;
    /// <summary>The most that was told of this flight.</summary>
    private StandReady _told;

    /// <summary>Once a second.</summary>
    /// <param name="ready">Null when it can't be told: nothing is said, and what was told stays.</param>
    /// <param name="atStand">The aircraft has not left its stand and stands still.</param>
    public void Look(string flightId, StandReady? ready, bool atStand, DateTimeOffset now)
    {
        if (flightId != _flight)
        {
            Drop();
            (_flight, _told) = (flightId, StandReady.NotYet);
        }
        if (!atStand || ready == StandReady.NotYet) Drop();
        // A fuelling that comes after "Boarding is done." is told too. With "_told == StandReady.NotYet" here it would not be.
        else if (ready is { } done && done > _told)
        {
            Drop();
            _told = done;
            _alert = $"stand:{now.ToUnixTimeMilliseconds()}";
            alerts.Raise(new(_alert, ToastKind.StandReady, "Ready at the stand",
                done == StandReady.Boarding ? "Boarding is done." : "Boarding and fuelling are done.", now));
        }
    }

    private void Drop()
    {
        if (_alert is { } id) alerts.Drop(id);
    }

    /// <param name="rows">The flight's service times. Only an end that was seen counts, and none from before a restart or a lost sim: those are final.</param>
    /// <param name="fuelCalled">The fuelling was called, ran or was done at some time since the sim's flight was loaded.</param>
    /// <returns>Null when it can't be told.</returns>
    public static StandReady? Ready(IReadOnlyList<ServiceRow> rows, HandlingStatus? said, bool fuelCalled, DateTimeOffset at)
    {
        if (Busy(said?.Boarding) || Busy(said?.Refuel) || said?.Pushback == HandlingState.Running) return StandReady.NotYet;
        // An empty state is no state: it may run again.
        if (said is not { Boarding: not null, Refuel: not null }) return null;
        if (Last(rows, StandService.Boarding) is not { } boarded) return StandReady.NotYet;
        var fuelled = Last(rows, StandService.Fuel);
        // Called and then passed over or not to be had is no fuelling. In any other state it may have run unseen.
        var unsure = fuelled is null ? fuelCalled && said.Refuel is not (HandlingState.NotAvailable or HandlingState.Bypassed) : !Ended(fuelled);
        if (!Ended(boarded) || unsure) return null;
        return !Rests(boarded, at) || (fuelled is not null && !Rests(fuelled, at)) ? StandReady.NotYet
            : fuelled is null ? StandReady.Boarding : StandReady.BoardingAndFuel;
    }

    private static bool Busy(HandlingState? state) => state is HandlingState.Called or HandlingState.Running;

    private static ServiceRow? Last(IReadOnlyList<ServiceRow> rows, StandService service) =>
        rows.LastOrDefault(r => r.Source == ServiceSource.Handling && r.Service == service);

    private static bool Ended(ServiceRow row) => row is { To: not null, Final: false };

    private static bool Rests(ServiceRow row, DateTimeOffset at) => at - row.To >= Settled;
}
