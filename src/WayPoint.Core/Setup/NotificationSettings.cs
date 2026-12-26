namespace WayPoint.Core.Setup;

/// <summary>Which Windows toasts wayPoint may show, and whether they sound. A file from before a setting reads it on.</summary>
/// <param name="Sound">Windows' own sound with each. Off: they come silent.</param>
public sealed record NotificationSettings(bool NeedsYou = true, bool Countdown = true, bool FlightDone = true, bool Updates = true,
    bool AtcAhead = true, bool AtcOnline = true, bool AtcMessages = true, [property: System.Text.Json.Serialization.JsonPropertyName(OldNames.OffNetwork)] bool OffNetwork = true, bool Away = true, bool WrongAltimeter = true,
    bool Sound = true);
