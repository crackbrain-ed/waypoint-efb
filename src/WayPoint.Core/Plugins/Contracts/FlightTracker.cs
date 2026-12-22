using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>What a line of the tracker's log says of the flight. Only the kind goes on, never the text.</summary>
public enum TrackerSign { TrackingStarted, OnGround, Flying, Completed, ReportSending, StartFailed }

/// <summary>
/// The program that follows an airline's flight and sends its report. The core reads the end of its log
/// (<see cref="ProgramAccess.DailyLog"/>), and the plugin knows the words in it. Which flight a line belongs to, and when
/// the report counts as sent, are the core's rules.
/// </summary>
public interface IFlightTracker : IRole
{
    /// <summary>
    /// What these lines say, in their order; one that says nothing is left out. They are text from outside and may hold names:
    /// nothing of them goes into the answer. Without an answer the same lines are given again.
    /// </summary>
    Answer<ImmutableList<TrackerSign>> Hear(ImmutableList<string> lines);
}
