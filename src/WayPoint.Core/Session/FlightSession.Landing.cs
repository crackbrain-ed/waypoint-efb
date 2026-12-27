using System.Globalization;
using WayPoint.Core.Notifications;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Session;

/// <summary>The landing, told once while the aircraft taxis in: the one alert of that taxi that doesn't wait for the stand.</summary>
public sealed partial class FlightSession
{
    private const double LandingTaxiSeconds = 5;

    /// <summary>The open flight seen in the air in this run, until its landing is told: a restart after the contact tells nothing old.</summary>
    private string? _flownInRun;
    private DateTimeOffset? _slowSince;

    /// <summary>
    /// With each sample recorded. The touchdown is there from the sample that begins the taxi in, 3 s after the contact, and nothing
    /// is added to it later than 2 s after the contact.
    /// </summary>
    private void FollowLanding(StoredFlight flight, DateTimeOffset at, SimSample sample, DateTimeOffset? previous)
    {
        if (flight.Status != FlightStatus.Open) _flownInRun = null;
        // In taxi in a sample off the ground is a bounce or a slip of the sim, and no other landing.
        else if (sample.OnGround == false && _detector?.Stage != FlightStage.TaxiIn) _flownInRun = flight.Id;
        if (_flownInRun != flight.Id) return;
        var taxis = _detector?.Stage == FlightStage.TaxiIn && _pause == 0 && sample.OnGround == true && sample.GroundSpeedKt < _stageRules.TakeOffRollKt;
        if (!taxis || at - previous > _rules.NoDataAfter) _slowSince = null;
        if (!taxis) return;
        _slowSince ??= at;
        if (at - _slowSince < TimeSpan.FromSeconds(LandingTaxiSeconds)) return;
        (_flownInRun, _slowSince) = (null, null);
        if (_figures is not { } figures || Judged(figures.View(flight), flight).Touchdown is not { } touchdown || LandingWords(touchdown) is not { } words) return;
        // Loud: the runway is left at this speed, and the quiet of the taxi in would hold it back to the stand.
        Alerts.Raise(new($"landing:{touchdown.At.ToUnixTimeMilliseconds()}", ToastKind.Landing, "Your landing", words, at, Loud: true));
    }

    /// <summary>Null when neither was read. The G is the judged one, never the peak as it was read.</summary>
    internal static string? LandingWords(TouchdownView touchdown)
    {
        var rate = touchdown.RateFpm is { } fpm ? $"Landing rate {ToastRules.Rate(fpm)}" : null;
        var g = touchdown.G is { } read ? $"{Math.Round((decimal)read, 1, MidpointRounding.AwayFromZero).ToString("0.0", CultureInfo.InvariantCulture)} G" : null;
        return (rate, g) switch
        {
            (null, null) => null,
            (_, null) => $"{rate}. wayPoint can't tell the G.",
            (null, _) => $"{g}. wayPoint can't tell the landing rate.",
            _ => $"{rate}, {g}.",
        };
    }
}
