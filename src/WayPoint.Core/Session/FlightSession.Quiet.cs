using WayPoint.Core.Places;
using WayPoint.Core.Recording;
using WayPoint.Core.Sim;
using WayPoint.Core.Stages;

namespace WayPoint.Core.Session;

/// <summary>Whether the pilot is too busy to be told or asked anything that can wait.</summary>
public sealed partial class FlightSession
{
    private const double RunwayLeftSeconds = 5;

    private DateTimeOffset? _slowSince, _unsureSince;
    /// <summary>As last known; until then the pilot counts as busy.</summary>
    private bool _critical = true;
    /// <summary>Since the landing. Another runway crossed on the way to the stand changes nothing.</summary>
    private bool _runwayLeft;

    /// <summary>With each sample, once its stage is known.</summary>
    private void FollowQuiet(DateTimeOffset at, SimSample sample, DateTimeOffset? previous)
    {
        if (_detector?.Stage != FlightStage.TaxiIn) _runwayLeft = false;
        // Without a place the speed alone says that the runway is left.
        var taxis = _detector?.Stage == FlightStage.TaxiIn && _pause == 0 && sample.OnGround == true && sample.GroundSpeedKt < _stageRules.RollOutKt
            && _placeNow is not { Kind: PlaceKind.Runway };
        _slowSince = !taxis ? null : at - previous > _rules.NoDataAfter ? at : _slowSince ?? at;
        _runwayLeft |= at - _slowSince >= TimeSpan.FromSeconds(RunwayLeftSeconds);
        IsCritical(at);
    }

    /// <summary>What can't be told now stays as it was, and only for a while: no quiet is without an end.</summary>
    private bool IsCritical(DateTimeOffset now)
    {
        var known = CriticalPhase.Holds(_detector?.Stage, _sample, _departureAltitudeFt, _stageRules,
            _flight?.State.Detector.Ground is { } ground && ground.Stage == _detector?.Stage ? ground.Now?.Part : null, _runwayLeft, _detector?.LevelsOff == true);
        _unsureSince = known is null ? _unsureSince ?? now : null;
        _critical = known ?? _critical;
        return _critical && !(now - _unsureSince >= CriticalPhase.UnsureFor) && !(now - _lastSampleAt >= CriticalPhase.UnsureFor);
    }

    private bool RaisesNothing(DateTimeOffset now)
    {
        if (IsCritical(now)) return true;
        // On the ground again the go-around is over, and what comes at the stand has its time.
        if (_runwayLeft || _detector?.Stage == FlightStage.OnStand) return false;
        return _flight is { } flight && (Lately(flight.State.Detector.RejectedAt) || Lately(WentAroundAt(flight)));

        bool Lately(DateTimeOffset? at) => now >= at && now - at < CriticalPhase.After;
    }

    private static DateTimeOffset? WentAroundAt(StoredFlight flight)
    {
        var rows = flight.Stages;
        for (var i = rows.Count - 1; i > 0; i--)
            if (rows[i].Stage == FlightStage.Climb && rows[i - 1].Stage == FlightStage.Approach) return rows[i].At ?? rows[i].NoticedAt;
        return null;
    }
}
