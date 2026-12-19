namespace WayPoint.Core.Stages;

public sealed record StageHint(string Source, FlightStage Stage, DateTimeOffset At);

/// <summary>A tool that can suggest a stage while the sim says can't tell. None is registered yet.</summary>
public interface IStageHintSource
{
    StageHint? Current { get; }
}
