using System.Globalization;
using WayPoint.Core.Notifications;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Session;

/// <summary>The landing, told once when the runway is left.</summary>
public sealed partial class FlightSession
{
    /// <summary>The open flight seen in the air in this run, until its landing is told: a restart after the contact tells nothing old.</summary>
    private string? _flownInRun;

    /// <summary>
    /// With each sample recorded. The touchdown is there from the sample that begins the taxi in, 3 s after the contact, and nothing
    /// is added to it later than 2 s after the contact.
    /// </summary>
    private void FollowLanding(StoredFlight flight, DateTimeOffset at, SimSample sample)
    {
        if (flight.Status != FlightStatus.Open) _flownInRun = null;
        // In taxi in a sample off the ground is a bounce or a slip of the sim, and no other landing.
        else if (sample.OnGround == false && _detector?.Stage != FlightStage.TaxiIn) _flownInRun = flight.Id;
        if (_flownInRun != flight.Id || !_runwayLeft) return;
        _flownInRun = null;
        if (_figures is not { } figures || Judged(figures.View(flight), flight).Touchdown is not { } touchdown || LandingWords(touchdown) is not { } words) return;
        Alerts.Raise(new($"landing:{touchdown.At.ToUnixTimeMilliseconds()}", ToastKind.Landing, "Your landing", words, at));
    }

    /// <summary>Null when neither was read. The G is the judged one, never the peak as it was read.</summary>
    internal static string? LandingWords(TouchdownView touchdown)
    {
        var rate = touchdown.RateFpm is { } fpm ? $"Landing rate {ToastRules.Rate(fpm)}" : null;
        var g = touchdown.G is { } read ? $"{Math.Round((decimal)read, 1, MidpointRounding.AwayFromZero).ToString("0.0", CultureInfo.InvariantCulture)} G" : null;
        return (rate, g) switch
        {
            (null, null) => null,
            (_, null) => $"{rate}. G: no reading.",
            (null, _) => $"{g}. Landing rate: no reading.",
            _ => $"{rate}, {g}.",
        };
    }
}
