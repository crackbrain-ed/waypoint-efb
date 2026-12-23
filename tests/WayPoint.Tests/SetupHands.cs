using WayPoint.App;
using WayPoint.Core.Outside;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>What a page saves of the program's own plugins, by the names the tests know it by.</summary>
internal static class SetupHands
{
    private static PluginManifest Of(string id) => Support.Programs.Declared(id)!;
    private static Task<SetupResult> Switch(SetupService setup, string id, SettingUse use, bool on, string? shown) => setup.SwitchAsync(Of(id), use, on, shown);

    public static Task<SetupResult> SimBriefAsync(this SetupService setup, string typed, string? shown, ReadReason reason, CancellationToken ct) => setup.PilotAsync(Of("simbrief"), typed, shown, reason, ct);
    public static Task<SetupResult> SkipSimBriefAsync(this SetupService setup, string? shown) => setup.SkipPilotAsync(Of("simbrief"), shown);
    public static Task<SetupResult> MakePlanAsync(this SetupService setup, bool on, string? shown) => Switch(setup, "simbrief", SettingUse.MakePlan, on, shown);
    public static Task<SetupResult> VatsimAsync(this SetupService setup, string typed, string? shown) => setup.AccountAsync(Of("vatsim"), typed, shown, SetupResult.BadMemberId);
    public static Task<SetupResult> SkipVatsimAsync(this SetupService setup, string? shown) => setup.SkipAsync(Of("vatsim"), shown);
    public static Task<SetupResult> AirlineAsync(this SetupService setup, string typed, string? shown) => setup.AccountAsync(Of("vamsys"), typed, shown, SetupResult.BadAirlineSite);
    public static Task<SetupResult> SkipAirlineAsync(this SetupService setup, string? shown) => setup.SkipAsync(Of("vamsys"), shown);
    public static Task<SetupResult> BookForMeAsync(this SetupService setup, bool on, string? shown) => Switch(setup, "vamsys", SettingUse.Book, on, shown);
    public static Task<SetupResult> ConnectForMeAsync(this SetupService setup, bool on, string? shown) => Switch(setup, "vpilot", SettingUse.Connect, on, shown);
    public static Task<SetupResult> TrackerAsync(this SetupService setup, bool on, string? shown) => Switch(setup, "pegasus", SettingUse.Handle, on, shown);
    public static Task<SetupResult> TrackerSubmitAsync(this SetupService setup, bool on, string? shown) => Switch(setup, "pegasus", SettingUse.Submit, on, shown);
    public static Task<SetupResult> CreditCeilingAsync(this SetupService setup, int ceiling, string? shown) =>
        setup.SaveAsync(Of("fr24"), Of("fr24").Settings.Find(s => s.Key == "ceiling"), ceiling, shown, SetupResult.BadCeiling);
}
