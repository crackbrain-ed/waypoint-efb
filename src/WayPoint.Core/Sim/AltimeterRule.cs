using WayPoint.Core.Stages;

namespace WayPoint.Core.Sim;

/// <summary>What the altimeter is set to. Other: the setting is read and fits none of the three.</summary>
public enum AltimeterKind { Std, Qnh, Qfe, Other }

/// <summary>What the pilot would set instead.</summary>
public enum AltimeterWrong { SetStandard, SetQnh }

/// <summary>The altimeter as the page gets it. It is there only while the setting is read and seen to follow the aircraft.</summary>
/// <param name="Hpa">The setting, to a tenth.</param>
/// <param name="Wrong">Null while nothing says it is wrong.</param>
/// <param name="QnhHpa">What the nearer airport reports; null without a report.</param>
/// <param name="QnhInHg">The same, where that airport reports inches of mercury.</param>
public sealed record AltimeterView(double Hpa, AltimeterKind Kind, AltimeterWrong? Wrong, int? QnhHpa, double? QnhInHg);

/// <param name="SettingHpa">Null when it was not read.</param>
/// <param name="FieldElevationFt">Of the airport the QNH is from; null when it is not known.</param>
/// <param name="TransitionFt">Null where no report gives one.</param>
public sealed record AltimeterFacts(double? SettingHpa, FlightStage? Stage, double? PressureAltitudeFt, double? HeightAboveGroundFt)
{
    public int? QnhHpa { get; init; }
    public double? QnhInHg { get; init; }
    public double? FieldElevationFt { get; init; }
    public int? TransitionFt { get; init; }
    /// <summary>How far the airport of the report is; null when it can't be told.</summary>
    public double? AirportNm { get; init; }

    /// <summary>The reported QNH as closely as the report gives it.</summary>
    internal double? Qnh => QnhInHg * AltimeterRule.HpaPerInHg ?? QnhHpa;
}

/// <summary>
/// The altimeter setting of one flight (plan C2). Not every aircraft passes its setting on to the sim, so the setting
/// counts only once it was seen to move after it had stood still: an aircraft may be loaded with any pressure, also the
/// airport's own, and the setting may jump while it loads. A missed warning is better than a false one. Every doubt gives no warning. Nothing is ever set.
/// </summary>
public sealed class AltimeterRule
{
    public const double StandardHpa = 1013.25, HpaPerInHg = 33.8639;
    /// <summary>1013 hPa and 29.92 inHg are both standard; 29.91, 29.93 and 1014 are not.</summary>
    private const double StandardWithin = 0.27;
    private const double QnhWithin = 1;
    /// <summary>One hPa more than for a QNH: the field's elevation is read with the height of the aircraft on its wheels.</summary>
    private const double QfeWithin = 2;
    private const double QfeAboveFt = 300;
    /// <summary>Less than one step of either knob, 1 hPa or 0.01 inHg.</summary>
    private const double Changed = 0.2;
    // First values, not tried in flights yet.
    public const double MarginFt = 2000;
    public const double QuietBelowFt = 1000;
    /// <summary>Further away than this an airport's transition level says nothing about where the aircraft is.</summary>
    public const double TransitionWithinNm = 60;
    /// <summary>So long the first setting has to stand unchanged before a change of it proves anything.</summary>
    public static readonly TimeSpan SettledAfter = TimeSpan.FromSeconds(30);

    /// <summary>After a gap as long as this in the readings the setting has to settle anew.</summary>
    private static readonly TimeSpan Gap = TimeSpan.FromSeconds(10);

    private (double Hpa, DateTimeOffset Since)? _stood;
    private DateTimeOffset _last;

    /// <summary>The setting was seen to follow the aircraft in this flight.</summary>
    public bool Followed { get; private set; }

    /// <summary>Another flight or another aircraft: what was seen before says nothing about it.</summary>
    public void Forget() => (_stood, Followed) = (null, false);

    /// <summary>Null while the setting is not read or not seen to follow: the page says "not read".</summary>
    public AltimeterView? Look(AltimeterFacts f, DateTimeOffset now)
    {
        if (f.SettingHpa is not { } setting) return null;
        if (!Followed) Watch(setting, now);
        return Followed ? new(Math.Round(setting, 1), KindOf(setting, f), WrongOf(setting, f), f.QnhHpa, f.QnhInHg) : null;
    }

    /// <summary>The start is the first setting that stood long enough; another one after it is the pilot's.</summary>
    private void Watch(double setting, DateTimeOffset now)
    {
        var broken = now < _last || now - _last >= Gap;
        _last = now;
        if (broken || _stood is not { } stood) _stood = (setting, now);
        else if (Math.Abs(setting - stood.Hpa) >= Changed)
        {
            if (now - stood.Since >= SettledAfter) Followed = true;
            else _stood = (setting, now);
        }
    }

    private static bool IsStandard(double setting) => Math.Abs(setting - StandardHpa) <= StandardWithin;
    private static bool FitsQnh(double setting, AltimeterFacts f) => f.Qnh is { } qnh && Math.Abs(setting - qnh) <= QnhWithin;

    private static AltimeterKind KindOf(double setting, AltimeterFacts f) =>
        IsStandard(setting) ? AltimeterKind.Std
        : FitsQnh(setting, f) ? AltimeterKind.Qnh
        : f.Qnh is { } qnh && f.FieldElevationFt is > QfeAboveFt and var field && Math.Abs(setting - QfeOf(qnh, field)) <= QfeWithin ? AltimeterKind.Qfe
        : AltimeterKind.Other;

    /// <summary>The pressure at the field, by the standard atmosphere.</summary>
    public static double QfeOf(double qnhHpa, double fieldFt) => qnhHpa * Math.Pow(1 - 6.8756e-6 * fieldFt, 5.2559);

    private static AltimeterWrong? WrongOf(double setting, AltimeterFacts f)
    {
        if (f.TransitionFt is not { } transition || f.AirportNm is not <= TransitionWithinNm || f.PressureAltitudeFt is not { } altitude || f.HeightAboveGroundFt is not >= QuietBelowFt) return null;
        return f.Stage switch
        {
            // Level flight counts with the climb: a setting forgotten on the way up is still wrong at the top.
            FlightStage.Climb or FlightStage.Cruise when altitude > transition + MarginFt && !IsStandard(setting) => AltimeterWrong.SetStandard,
            // Without a reported QNH, or with one that fits standard, standard may be right.
            FlightStage.Descent or FlightStage.Approach when altitude < transition - MarginFt && IsStandard(setting) && f.Qnh is not null && !FitsQnh(setting, f) => AltimeterWrong.SetQnh,
            _ => null,
        };
    }
}
