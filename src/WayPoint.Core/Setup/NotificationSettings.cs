namespace WayPoint.Core.Setup;

/// <summary>Which Windows toasts wayPoint may show. A file from before a setting reads it on.</summary>
public sealed record NotificationSettings(bool NeedsYou = true, bool Countdown = true, bool FlightDone = true, bool Updates = true,
    bool AtcAhead = true, bool AtcOnline = true, bool AtcMessages = true, bool OffVatsim = true, bool Away = true);
