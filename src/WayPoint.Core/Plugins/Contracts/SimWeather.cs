using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>The weather the sim flies, as its program gave it last.</summary>
/// <param name="WrittenAt">When the program wrote it.</param>
/// <param name="Metars">By the airport's code. Text from outside: the core reads it, and it is shown as text.</param>
public sealed record SimWeather(DateTimeOffset WrittenAt, ImmutableDictionary<string, string> Metars);

/// <summary>
/// The program that gives the sim its weather. One weather program at a time: the core offers the swap with another, and the
/// others are switched off with it. It is read while it runs and never told anything.
/// </summary>
public interface ISimWeather : IRole
{
    /// <param name="airports">Those of the flight. One the program has no report for is missing from the answer.</param>
    Task<Answer<SimWeather>> ReadAsync(ImmutableList<string> airports, CancellationToken ct);
}
