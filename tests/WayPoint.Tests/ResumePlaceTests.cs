using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;
using S = WayPoint.Core.Stages.FlightStage;

namespace WayPoint.Tests;

/// <summary>Resume takes up the flight only where the aircraft can be its own.</summary>
public sealed class ResumePlaceTests : IDisposable
{
    /// <summary>One NM along the parallel the flights are flown on.</summary>
    private const double Nm = 0.02035;
    private readonly TempFolder _folder = new();
    private Rig _rig;

    public ResumePlaceTests() => _rig = new(_folder);

    public void Dispose()
    {
        _rig.Dispose();
        _folder.Dispose();
    }

    private InterruptionView? Question => _rig.Now.Flight!.Interruption;
    private double LastLon => (_rig.T - 1) * 0.001 - 25;

    /// <summary>Parked, taxi, climb and cruise; the last reading is 20 NM from the stand.</summary>
    private string Cruise()
    {
        _rig.Connect().Parked().Taxi().Climb(200).Level(200, 7500);
        Assert.Equal(S.Cruise, _rig.Now.Stage.Id);
        return _rig.Id;
    }

    private Rig Restart(int seconds)
    {
        _rig.Session.Shutdown(At(_rig.T));
        var t = _rig.T + seconds;
        _rig.Dispose();
        return _rig = new(_folder) { T = t };
    }

    private Rig Flies(double lon, int seconds, double from = 7500) => _rig.Run(seconds, t => Air(from, t) with { Longitude = lon + (t % 1000) * 1e-6 });
    private CommandResult Resume() => _rig.Session.Resume(_rig.Id, At(_rig.T));

    [Theory]
    [InlineData(0, true, false)]
    [InlineData(0, true, true)]
    [InlineData(9.8, true, false)]
    [InlineData(9.8, true, true)]
    [InlineData(10.3, false, false)]
    [InlineData(10.3, false, true)]
    [InlineData(300, false, false)]
    [InlineData(300, false, true)]
    public void After_MSFS_closed_only_an_aircraft_near_the_last_reading_goes_on_with_the_flight(double off, bool fits, bool pressedBefore)
    {
        var id = Cruise();
        var (last, lost) = (LastLon, At(_rig.T - 1));
        var rows = _rig.Store.LoadTrack(id).Count;
        _rig.Close().T += 3600;
        if (pressedBefore) Assert.Equal(CommandResult.Ok, Resume());
        _rig.Connect();
        Flies(last + off * Nm, 20);
        if (!pressedBefore)
        {
            Assert.Equal((!fits, fits), (Question!.ResumeWaits, Question.Elsewhere is null));
            Assert.Equal(CommandResult.Ok, Resume());
        }
        Assert.Equal(fits ? FlightStatus.Open : FlightStatus.Interrupted, _rig.Now.Flight!.Status);
        if (fits) return;

        Assert.Equal((true, new ElsewhereView(null, (int)Math.Round(off), true)), (Question!.ResumeWaiting, Question.Elsewhere));
        Assert.Equal(CommandResult.NotInterrupted, Resume());
        Flies(last + off * Nm, 30);
        Assert.Equal(FlightStatus.Interrupted, _rig.Now.Flight!.Status);
        // The last position is loaded: nothing more is to be pressed.
        _rig.Load();
        Flies(last, 5);
        var back = _rig.T - 5;
        Assert.Equal((id, FlightStatus.Open, S.Cruise), (_rig.Id, _rig.Now.Flight!.Status, _rig.Now.Flight.Stages[^1].Id));
        _rig.Session.Shutdown(At(_rig.T));
        var track = _rig.Store.LoadTrack(id);
        Assert.All(track.Skip(rows), r => Assert.InRange(r.Sample.Longitude!.Value, last - 0.01, last + 0.01));
        Assert.All(track, r => Assert.Equal(0, r.Segment));
        var gap = Assert.Single(_rig.Store.Load(id)!.Gaps);
        Assert.InRange((gap.From - lost).TotalSeconds, 0, 1);
        Assert.Equal(At(back), gap.To);
    }

    [Theory]
    [InlineData(1, 25, true)]
    [InlineData(1, 40, false)]
    [InlineData(60, 900, true)]
    [InlineData(60, 1050, false)]
    public void While_wayPoint_was_closed_the_aircraft_may_have_flown_on(int minutes, double off, bool fits)
    {
        Cruise();
        var last = LastLon;
        Restart(minutes * 60).Connect();
        Flies(last + off * Nm, 5);
        Assert.Equal(fits, Question!.Elsewhere is null);
        Assert.Equal(!fits, Question.ResumeWaits);
    }

    [Fact]
    public void Set_back_while_wayPoint_was_closed_and_flown_again_the_report_is_the_pilots()
    {
        _rig.Connect().Parked().Taxi().Climb(200);
        var (id, last) = (_rig.Id, LastLon);
        Restart(60);
        Assert.Equal(CommandResult.Ok, Resume());
        _rig.Connect().Parked(10);
        Assert.True(Question!.ResumeWaiting);
        // From the stand it flies through the last place, with no load and no jump.
        for (var lon = -25.0; lon < last; lon += 0.02) _rig.Run(8, t => Air(5000 + (t % 100), t) with { Longitude = lon + (t % 100) * 1e-4 });
        Assert.Equal((id, FlightStatus.Open), (_rig.Id, _rig.Now.Flight!.Status));
        _rig.Session.Shutdown(At(_rig.T));
        var state = _rig.Store.Load(id)!.State;
        Assert.Equal((true, false), (state.ReportMarks?.Interrupted, state.OnlyRestartHid));
    }

    [Fact]
    public void Another_flight_that_passes_the_last_place_under_the_question_stays_in_one_piece()
    {
        var id = Cruise();
        var from = _rig.T;
        _rig.Load().Parked().Run(10, t => Ground(10, true, lon: -25 + (t - from) * 1e-5)).Run(500, t => Air(5000 + (t % 100), t) with { Longitude = -25 + (t - from) * 0.001 });
        Assert.NotNull(Question!.Elsewhere);
        Assert.Equal(CommandResult.Ok, _rig.Session.EndAsIncomplete(id, At(_rig.T)));
        Assert.NotEqual(id, _rig.Id);
        Assert.Equal(516, _rig.Store.LoadTrack(_rig.Id).Count);
    }

    [Theory]
    [InlineData("loaded again in the climb")]
    [InlineData("MSFS closed in the climb")]
    [InlineData("wayPoint closed in the climb")]
    [InlineData("MSFS closed on the approach")]
    public void Set_back_to_the_departure_is_no_return_and_the_question_stays(string how)
    {
        _rig.Connect().Parked().Taxi().Climb(60);
        if (how.EndsWith("approach", StringComparison.Ordinal))
            _rig.Climb(60, 2600).Run(60, t => Air(4600 - (t % 60) * 35, t, 2000)).Run(30, t => Air(2500 - (t % 30) * 20, t, 1500));
        var id = _rig.Id;
        Assert.Equal(how.EndsWith("approach", StringComparison.Ordinal) ? S.Approach : S.Climb, _rig.Now.Stage.Id);
        if (how.StartsWith("wayPoint", StringComparison.Ordinal)) Restart(60).Connect();
        else if (how.StartsWith("MSFS", StringComparison.Ordinal)) _rig.Close().Connect();
        else _rig.Load();
        _rig.Parked(60);

        Assert.True(Question!.Elsewhere is { SeenInAir: true });
        Assert.Equal(CommandResult.Ok, Resume());
        _rig.Parked(60);
        var flight = _rig.Now.Flight!;
        Assert.Equal((id, FlightStatus.Interrupted), (flight.Id, flight.Status));
        Assert.DoesNotContain(flight.Stages, s => s.Id is S.TaxiIn or S.OnStand);
        Assert.Null(_rig.Store.Load(id)!.State.End);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_question_stands_after_a_restart_however_long_it_was(bool pressed)
    {
        var id = Cruise();
        var last = LastLon;
        _rig.Close().Connect().Run(20, _ => Ground(lat: -30));
        if (pressed) Assert.Equal(CommandResult.Ok, Resume());
        Assert.Equal(301, Question!.Elsewhere!.Nm);

        Restart(12 * 3600).Connect().Run(20, _ => Ground(lat: -30));
        Assert.Equal((id, FlightStatus.Interrupted, false, true), (_rig.Id, _rig.Now.Flight!.Status, Question!.ResumeWaiting, Question.ResumeWaits));
        Assert.Equal(301, Question.Elsewhere!.Nm);

        _rig.Load();
        Flies(last, 5);
        Assert.Equal((null, false), (Question!.Elsewhere, Question.ResumeWaits));
        Assert.Equal(CommandResult.Ok, Resume());
        Assert.Equal(FlightStatus.Open, _rig.Now.Flight!.Status);
        Assert.All(_rig.Store.LoadTrack(id), r => Assert.Equal(-35, r.Sample.Latitude));
    }

    [Fact]
    public void A_flight_flown_elsewhere_under_the_question_is_kept_apart_from_the_one_that_goes_on()
    {
        var id = Cruise();
        var last = LastLon;
        _rig.Load().Run(6, _ => Ground(lat: 20, lon: 20)).Run(20, t => Ground(10, true, 20, 20 + (t % 100) * 1e-5)).Run(20, _ => Ground(lat: 20, lon: 20));
        _rig.Load();
        Flies(last, 5);
        Assert.Equal(CommandResult.Ok, Resume());
        Flies(last, 5);
        _rig.Session.Shutdown(At(_rig.T));

        Assert.Equal((id, FlightStatus.Open), (_rig.Id, _rig.Now.Flight!.Status));
        Assert.All(_rig.Store.LoadTrack(id), r => Assert.Equal(-35, r.Sample.Latitude));
        var other = _rig.Store.LoadNewest("real", 5).Single(f => f.Id != id);
        Assert.Equal(FlightStatus.Incomplete, other.Status);
        Assert.All(_rig.Store.LoadTrack(other.Id), r => Assert.Equal(20, r.Sample.Latitude));
        Assert.Null(_rig.Store.Load(id)!.State.Elsewhere);
    }

    [Fact]
    public void The_aircraft_moves_on_under_the_question_and_MSFS_closes_again()
    {
        var id = Cruise();
        _rig.Close().Connect().Level(400, 7500);
        Assert.Null(Question!.Elsewhere);
        // 20 NM on: where it was then is the flight's last place.
        _rig.Close().Connect().Level(5, 7500);
        Assert.Null(Question!.Elsewhere);
        Assert.Equal(CommandResult.Ok, Resume());
        Assert.Equal((id, FlightStatus.Open), (_rig.Id, _rig.Now.Flight!.Status));
    }

    [Fact]
    public void In_the_menu_and_without_a_reading_Resume_waits()
    {
        Cruise();
        _rig.Load(mainMenu: true).Run(3, _ => Ground(lat: 0, lon: 90.0003));
        Assert.Equal((null, true), (Question!.Elsewhere, Question.ResumeWaits));
        Assert.Equal(CommandResult.Ok, Resume());
        Assert.True(Question!.ResumeWaiting);
    }
}
