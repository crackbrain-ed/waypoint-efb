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

    /// <summary>How often the sim is looked for while it runs, and Pegasus's log while it is waited for.</summary>
    public static readonly TimeSpan RunningEvery = TimeSpan.FromSeconds(5);
}
