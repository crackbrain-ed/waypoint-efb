namespace WayPoint.Core.Sim;

// Metres count east and north from the airport's reference position, headings are true degrees, and a type, name, suffix
// or designator is the sim's own number. A list's place is the sim's own index, so none is left out of a list.

/// <summary>One airport as the sim gives it, whole: one that could not be read in full is null, never half a map.</summary>
/// <param name="Names">The taxi names. The first is empty: a path without a name points to it.</param>
public sealed record AirportMap(string Ident, double Latitude, double Longitude, IReadOnlyList<AirportRunway> Runways,
    IReadOnlyList<AirportStand> Stands, IReadOnlyList<TaxiPoint> Points, IReadOnlyList<TaxiPath> Paths, IReadOnlyList<string> Names);

/// <param name="Latitude">Of its middle, as the longitude.</param>
/// <param name="HeadingDeg">Of the first end; the second looks the other way.</param>
public sealed record AirportRunway(double Latitude, double Longitude, double HeadingDeg, double LengthM, double WidthM, RunwayName First, RunwayName Second);

/// <param name="Number">1 to 36; 37 to 44 are N, NE and on round to NW.</param>
/// <param name="Designator">0 none, 1 L, 2 R, 3 C, 4 W, 5 A, 6 B.</param>
public sealed record RunwayName(int Number, int Designator);

/// <param name="Type">13 is a place for vehicles, 12 for fuel, 11 a dock.</param>
/// <param name="Name">0 none, 1 to 11 a word, 12 to 37 a gate's letter from A to Z.</param>
/// <param name="Suffix">Numbered as the name.</param>
public sealed record AirportStand(int Type, int Name, int Suffix, int Number, double HeadingDeg, double RadiusM, double EastM, double NorthM);

public sealed record TaxiPoint(double EastM, double NorthM);

/// <param name="Type">1 taxi, 2 runway and its turn-offs, 3 to a stand, 4 path, 5 closed, 6 vehicle, 7 road, 8 painted line.</param>
/// <param name="End">A taxi point's index as the start is, but a stand's index on a path of type 3.</param>
/// <param name="NameIndex">Into the airport's names.</param>
public sealed record TaxiPath(int Type, double WidthM, int Start, int End, int NameIndex);
