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
    /// <summary>The way down is quiet to its end, also where the ground or a level part would say otherwise.</summary>
    private bool _goesDown;
    /// <summary>Since the landing. Another runway crossed on the way to the stand changes nothing.</summary>
    private bool _runwayLeft;

    /// <summary>With each sample, once its stage is known.</summary>
    private void FollowQuiet(DateTimeOffset at, SimSample sample, DateTimeOffset? previous)
    {
        var onRunway = sample.OnRunway == true || _placeNow is { Kind: PlaceKind.Runway };
        // Fast on a runway again, it takes off or lands once more.
        if (_detector?.Stage != FlightStage.TaxiIn || (onRunway && sample.GroundSpeedKt >= _stageRules.RollOutKt)) _runwayLeft = false;
        _goesDown = _detector?.Stage is FlightStage.Descent && _goesDown;
        if (_atcWatch is { } atc) atc.Landed = _detector?.Stage is FlightStage.TaxiIn or FlightStage.OnStand;
        // Without a place the speed alone says that the runway is left.
        var taxis = _detector?.Stage == FlightStage.TaxiIn && _pause == 0 && sample.OnGround == true && sample.GroundSpeedKt < _stageRules.RollOutKt && !onRunway;
        _slowSince = !taxis ? null : at - previous > _rules.NoDataAfter ? at : _slowSince ?? at;
        _runwayLeft |= at - _slowSince >= TimeSpan.FromSeconds(RunwayLeftSeconds);
        IsCritical(at);
    }

    /// <summary>What can't be told now stays as it was, and only for a while: no quiet is without an end.</summary>
    private bool IsCritical(DateTimeOffset now)
    {
        var known = CriticalPhase.Holds(_detector?.Stage, _sample, FieldFt(), _stageRules,
            _flight?.State.Detector.Ground is { } ground && ground.Stage == _detector?.Stage ? ground.Now?.Part : null, _runwayLeft, _detector?.LevelsOff == true);
        if (_detector?.Stage == FlightStage.Descent)
        {
            _goesDown |= known == true;
            if (_goesDown && known == false) known = true;
        }
        _unsureSince = known is null ? _unsureSince ?? now : null;
        _critical = known ?? _critical;
        return _critical && !(now - _unsureSince >= CriticalPhase.UnsureFor) && !(now - _lastSampleAt >= CriticalPhase.UnsureFor);
    }

    private bool RaisesNothing(DateTimeOffset now)
    {
        if (IsCritical(now) || EmergencyOn) return true;
        // On the ground again the go-around is over, and what comes at the stand has its time.
        if (_runwayLeft || _detector?.Stage == FlightStage.OnStand) return false;
        return AfterRejected(now) || AfterEmergency(now) || (_flight is { } flight && Lately(WentAroundAt(flight), now));
    }

    private bool AfterRejected(DateTimeOffset now) => Lately(_flight?.State.Detector.RejectedAt, now);

    private bool AfterEmergency(DateTimeOffset now) => Lately(LastEmergency(_flight)?.To, now);

    private static bool Lately(DateTimeOffset? at, DateTimeOffset now) => now >= at && now - at < CriticalPhase.After;

    /// <summary>Of the airport the aircraft climbs from or comes down to. After a go-around that is the destination.</summary>
    private double? FieldFt() => _detector?.Stage == FlightStage.Descent || (_flight is { } flight && WentAroundAt(flight) is not null)
        ? PlanFlown?.Destination.ElevationFt : _departureAltitudeFt ?? Plan?.Picked?.Origin.ElevationFt;

    /// <summary>What was read under an open question may be another flight's.</summary>
    private static IReadOnlyList<DateTimeOffset?>? GoArounds(StoredFlight flight)
    {
        var rows = flight.Stages.Standing().Where(r => r is { Segment: 0, Stage: not null }).ToList();
        return rows.Where((r, i) => i > 0 && r.Stage == FlightStage.Climb && rows[i - 1].Stage == FlightStage.Approach).Select(r => r.At).ToList() is { Count: > 0 } all ? all : null;
    }

    private static DateTimeOffset? WentAroundAt(StoredFlight flight)
    {
        var rows = flight.Stages;
        for (var i = rows.Count - 1; i > 0; i--)
            if (rows[i].Stage == FlightStage.Climb && rows[i - 1].Stage == FlightStage.Approach) return rows[i].At ?? rows[i].NoticedAt;
        return null;
    }
}
