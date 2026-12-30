namespace WayPoint.Core.Insights;

/// <summary>Why something can't be told. The list is closed: the page has words for each.</summary>
public static class Reasons
{
    public const string NoRunwayData = "noRunwayData", NoTouchdown = "noTouchdown", TouchdownUnseen = "touchdownUnseen",
        NotRecorded = "notRecorded", NeverMoved = "neverMoved", NoGlideSlope = "noGlideSlope", NeedleAtStop = "needleAtStop",
        Gap = "gap", SimRate = "simRate", Slew = "slew", BeganBelow = "beganBelow", WindowShort = "windowShort",
        NoPlan = "noPlan", NoPlanTimes = "noPlanTimes", NoPlanWind = "noPlanWind", NoWind = "noWind",
        NoTakeOff = "noTakeOff", NoTops = "noTops", Online = "online", NoSchedule = "noSchedule", NoTimes = "noTimes",
        GoAroundTime = "goAroundTime", FuelUnproven = "fuelUnproven", Unreadable = "unreadable", PlanUnread = "planUnread",
        NoRunwayMatch = "noRunwayMatch", NoPlaceHere = "noPlaceHere", PlaceUnsure = "placeUnsure", RunwayUnsure = "runwayUnsure", Before1016 = "before1016",
        NotKept = "notKept", NotRead = "notRead", NotThere = "notThere", OtherWay = "otherWay", SceneryBeside = "sceneryBeside",
        NotAsPlanned = "notAsPlanned";

    public static IReadOnlyList<string> All { get; } =
    [
        NoRunwayData, NoTouchdown, TouchdownUnseen, NotRecorded, NeverMoved, NoGlideSlope, NeedleAtStop, Gap, SimRate, Slew,
        BeganBelow, WindowShort, NoPlan, NoPlanTimes, NoPlanWind, NoWind, NoTakeOff, NoTops, Online, NoSchedule, NoTimes,
        GoAroundTime, FuelUnproven, Unreadable, PlanUnread, NoRunwayMatch, NoPlaceHere,
        PlaceUnsure, RunwayUnsure, Before1016, NotKept, NotRead, NotThere, OtherWay, SceneryBeside, NotAsPlanned,
    ];
}
