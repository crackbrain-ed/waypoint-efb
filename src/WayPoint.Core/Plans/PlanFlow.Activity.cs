using WayPoint.Core.Booking;
using WayPoint.Core.Network;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plans;

/// <summary>Where each action of wayPoint's stands, read from what the asks' words are made of. Nothing is decided here.</summary>
public sealed partial class PlanFlow
{
    // The limits the steps themselves go by.
    private static readonly BookingLimits BookingWaits = new();
    private static readonly PlanStepLimits MakingWaits = new();
    private static readonly FilingLimits FilingWaits = new();

    /// <summary>Null for an ask wayPoint does nothing on, or not now.</summary>
    private AskActivity? ActivityOf(AskId id) => id switch
    {
        AskId.MakePlan when Back is { Looks: true } => null,
        AskId.MakePlan when _airline => Booking is { } step ? AskActivity.Of(step.At, Longest(step.At)) with { Notices = step.Notices } : null,
        AskId.MakePlan => Making is { } step ? AskActivity.Of(step.At, Longest(step.At)) : null,
        AskId.SubmitFiling => Filing is { } step ? AskActivity.Of(step.At, Longest(step.At)) : null,
        AskId.Connect => Client?.ConnectAt is { } at ? AskActivity.Of(at, NetworkClient.ClientHandling.Longest(at)) : null,
        AskId.Disconnect => Client?.DisconnectAt is { } at ? AskActivity.Of(at, NetworkClient.ClientHandling.Longest(at)) : null,
        _ => Handling is { On: true } words && words.StandsAt(id) is { } stands ? AskActivity.Of(stands.At, stands.Longest) : null,
    };

    /// <summary>Only what the activity alone would tell wrong, or not at all.</summary>
    private LeftTo? LeftToOf(AskId id, bool amber, bool reads) => id switch
    {
        AskId.MakePlan when reads => LeftTo.WayPoint,
        AskId.MakePlan when (_airline ? BookedNoPlan || FoundBooking is not null : MakingOver) => LeftTo.Pilot,
        AskId.SubmitFiling when FiledUnseen || (FilingPressed && Filing is { At: FilingAt.Unread or FilingAt.StillConnected or FilingAt.Limited }) => LeftTo.Pilot,
        _ when AskIds.Tracker(id) => Handling is { On: true } words && words.Of(id) is { } own ? own.LeftTo : amber ? LeftTo.Pilot : null,
        _ => null,
    };

    // The longest the steps wait at one state before they stop there. None where the pilot is waited for, or nothing is.
    private static TimeSpan? Longest(BookingAt at) => at switch
    {
        BookingAt.Opening or BookingAt.Finding or BookingAt.FormOpening => BookingWaits.Load,
        BookingAt.Aircraft or BookingAt.Setting or BookingAt.Checking => BookingWaits.Trouble,
        BookingAt.Pressed => BookingWaits.Booked,
        _ => null,
    };

    private static TimeSpan? Longest(MakingAt at) => at switch
    {
        MakingAt.Working => MakingWaits.Load, MakingAt.Pressed => MakingWaits.Briefing, _ => null,
    };

    private static TimeSpan? Longest(FilingAt at) => at switch
    {
        FilingAt.Checking => Session.FlightSession.FeedWait, FilingAt.Working => FilingWaits.Load, FilingAt.Pressed => FilingWaits.Confirm, _ => null,
    };
}
