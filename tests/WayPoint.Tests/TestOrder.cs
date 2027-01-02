using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: TestCollectionOrderer("WayPoint.Tests.BrowserTestsFirst", "WayPoint.Tests")]

namespace WayPoint.Tests;

/// <summary>
/// The lanes of the browser tests start first, then the classes that take longest, the longest first: a long chain started
/// late has the whole run wait for it. The other collections keep xUnit's own order.
/// </summary>
public sealed class BrowserTestsFirst : ITestCollectionOrderer
{
    // Only classes without [Collection]: the others start with their collection, whose name is not theirs.
    private static readonly Type[] Longest =
    [
        typeof(StageBriefTests), typeof(Plugins.PluginSwitchHostTests), typeof(VPilotHostTests),
        typeof(PegasusOnePressRestartHostTests), typeof(LockHostTests), typeof(PegasusHandlingHostTests),
        typeof(Plugins.ExampleWithoutTests), typeof(InsightsHostTests), typeof(ToldAtLandingTests),
        typeof(PegasusPagesStepsHostTests), typeof(StageSnapshotTests), typeof(PegasusTakenBackLaterHostTests),
        typeof(PilotNameTests), typeof(Plugins.TrackerPressTests), typeof(Plugins.SwitchedOffPegasusPressTests),
        typeof(PinnedFlightTests), typeof(FakeRunTests), typeof(PinnedUnsentReportTests), typeof(PinnedHandledTests),
        typeof(PinnedFlightSimBriefTests), typeof(Plugins.RoleMissingTests), typeof(PegasusTakenBackLastHostTests),
        typeof(FilingWindowHostTests), typeof(PlanSessionAwayTests), typeof(PlanSessionUnaskedTests), typeof(PlanSessionPlanFirstTests),
        typeof(PegasusHandlingAskHostTests), typeof(PegasusTakenBackHostTests), typeof(Plugins.PluginOffInFlightTests),
        typeof(FramingHeaderTests), typeof(WindowPressTakenBackTests), typeof(PinnedFlightOfflineTests),
        typeof(Plugins.PluginOffBeforeTests), typeof(Plugins.ProductWordTests), typeof(PlanSessionTests),
        typeof(Plugins.SwitchedOffTests), typeof(BackupHostTests), typeof(PhoneHostTests), typeof(Plugins.FlightTrackerTests),
        typeof(ReportKeptRestartTests), typeof(AltimeterSessionTests), typeof(TabletPackageTests), typeof(AppUpdatesTests),
        typeof(PegasusPagesHostTests), typeof(PegasusOnePressNextFlightHostTests), typeof(DispatchGateTests),
        typeof(AirlinePressHostTests), typeof(OnlyOnAPressTests), typeof(ReportKeptTests), typeof(Plugins.ExampleServicesTests),
        typeof(PegasusOnePressHostTests), typeof(BookingRestartTests), typeof(SessionRestartTests),
        typeof(Plugins.SwitchedOffPegasusTests), typeof(VamsysRunTests), typeof(LogbookWorkTests), typeof(PinnedAskPressesTests),
        typeof(SimCardRouteTests), typeof(AirlineListsRoutesTests), typeof(SetupRouteTests), typeof(Plugins.InventedFlightTests),
    ];

    // The name xUnit gives the collection of a class that names none.
    private static readonly Dictionary<string, int> Places =
        Longest.Select((type, place) => (type, place)).ToDictionary(l => $"Test collection for {l.type.FullName}", l => l.place);

    private readonly DefaultTestCollectionOrderer _default = new();

    public IEnumerable<ITestCollection> OrderTestCollections(IEnumerable<ITestCollection> testCollections) =>
        _default.OrderTestCollections(testCollections).OrderBy(c =>
            WebView2Tests.Lanes.Contains(c.DisplayName) ? -1 : Places.GetValueOrDefault(c.DisplayName, Longest.Length));
}
