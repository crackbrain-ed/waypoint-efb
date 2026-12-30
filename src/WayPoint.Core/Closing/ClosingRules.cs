namespace WayPoint.Core.Closing;

/// <summary>The times of closing the tools once the sim has gone.</summary>
public static class ClosingRules
{
    /// <summary>How long the sim must stay gone.</summary>
    public static readonly TimeSpan Gone = TimeSpan.FromSeconds(30);

    /// <summary>The most one reading adds to that, so a sleeping PC or a stalled loop can't skip the countdown.</summary>
    public static readonly TimeSpan MaxStep = TimeSpan.FromSeconds(2);

    /// <summary>How long an asked tool is waited for.</summary>
    public static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(15);

    /// <summary>How often the sim is looked for while it runs, and whether a program may go while it is waited for.</summary>
    public static readonly TimeSpan RunningEvery = TimeSpan.FromSeconds(5);

    /// <summary>How long one look waits for what the programs' plugins say. With the second between two looks it is no more than <see cref="MaxStep"/>, so no countdown gets longer.</summary>
    public static readonly TimeSpan GuardWait = TimeSpan.FromSeconds(1);

    /// <summary>How long a program is held back for a report the pilot is not asked about any more. After it the program is left open.</summary>
    public static readonly TimeSpan ReportWait = TimeSpan.FromMinutes(5);

    /// <summary>The log says that a report was sent, and nothing proves that it went through.</summary>
    private const string Unproven = "reportUnproven";
    private const string NotReported = "notReported";

    /// <summary>Why a program may not be asked to close yet: the words the page has a sentence for.</summary>
    private static readonly string[] Reasons = [NotReported, Unproven];

    /// <summary>What stands for the answer of a plugin that was asked and gave none.</summary>
    public static readonly Plugins.Contracts.ClosingWait NoAnswer = new("");

    /// <summary>
    /// The answer of the tracker's plugin when nobody understood the last lines of its log: a proof that is missing then may
    /// just not have been seen, so that it is missing can't be told either.
    /// </summary>
    public static Plugins.Contracts.ClosingWait? WithLinesMissed(Plugins.Contracts.ClosingWait? said) => said?.Because == Unproven ? NoAnswer : said;

    /// <summary>The answer of the tracker's plugin once nothing more comes of the report. The log's own word holds only until it has a new flight.</summary>
    public static Plugins.Contracts.ClosingWait? WithReportSettled(Plugins.Contracts.ClosingWait? said, Session.FlightReport report) =>
        said?.Because is Unproven || (said?.Because is NotReported && report.By != Session.SaidBy.TrackerLog) ? new(null) : said;

    /// <summary>
    /// Why the program stays open on this answer of its plugin, or null when it may close. Without an answer, and with a reason
    /// nobody knows, it can't be told, and the program stays.
    /// </summary>
    public static string? Because(string program, Plugins.Contracts.ClosingWait? said) =>
        said is { Because: null } ? null : said is { Because: { } why } && Reasons.Contains(why) ? why : $"{program}CantTell";
}
