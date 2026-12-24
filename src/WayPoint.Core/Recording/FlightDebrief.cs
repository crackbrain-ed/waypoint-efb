using WayPoint.Core.Session;

namespace WayPoint.Core.Recording;

/// <summary>
/// A completed flight worked out from its stored rows and stages alone. Both tops come from the samples, by
/// <see cref="FlightTops"/>.
/// </summary>
public static class FlightDebrief
{
    public static DebriefView From(StoredFlight flight, IReadOnlyList<TrackRow> rows)
    {
        var figures = FlightFigures.From(rows, flight.Stages);
        var view = figures.View(flight);
        return new(flight.Id, flight.AircraftTitle, flight.Source, flight.StartedAt, flight.EndedAt,
            FlightSession.StartOf(flight.Start), view,
            figures.TopOfClimbAt(flight.Stages), figures.TopOfDescentAt(flight.Stages), figures.Profile())
        {
            FlownLevelFt = figures.FlownLevelFt(flight.Stages),
            Aways = flight.State.Aways,
        };
    }
}
