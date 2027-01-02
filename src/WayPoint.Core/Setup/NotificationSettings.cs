using WayPoint.Core.Notifications;

namespace WayPoint.Core.Setup;

/// <summary>Which notifications wayPoint may show, where they go, and whether Windows sounds with them. A file from before a setting reads it on.</summary>
/// <param name="Sound">Windows' own sound with each. Off: they come silent.</param>
/// <param name="Where">Windows, the sim, both, or Automatic. For all of them.</param>
public sealed record NotificationSettings(bool NeedsYou = true, bool Countdown = true, bool FlightDone = true, bool Updates = true,
    bool AtcAhead = true, bool AtcOnline = true, bool AtcMessages = true, [property: System.Text.Json.Serialization.JsonPropertyName(OldNames.OffNetwork)] bool OffNetwork = true, bool Away = true, bool WrongAltimeter = true,
    bool Sound = true, bool Landing = true, bool TopOfDescent = true, bool ArrivalChanged = true, bool StandReady = true, bool PilotMessages = true,
    [property: System.Text.Json.Serialization.JsonConverter(typeof(NotifyWhereText))] NotifyWhere Where = NotifyWhere.Automatic);
