namespace WayPoint.Core.Stages;

public enum FlightStage { Prepare, TaxiOut, Climb, Cruise, Descent, Approach, TaxiIn, OnStand }

public enum StageBasis { Observed, Inferred, Hint }

/// <param name="Stage">Null means can't tell.</param>
/// <param name="At">Null when the moment was not seen.</param>
public sealed record StageChange(FlightStage? Stage, DateTimeOffset? At, StageBasis Basis);
