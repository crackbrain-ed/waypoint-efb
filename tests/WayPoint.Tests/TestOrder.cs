using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: TestCollectionOrderer("WayPoint.Tests.BrowserTestsFirst", "WayPoint.Tests")]

namespace WayPoint.Tests;

/// <summary>
/// The lanes of the browser tests start first. In a lane the tests run one at a time, so they are the longest chains of the
/// run: started first, the other tests run beside them on the other cores; started later, the run waits that much longer.
/// The other collections keep xUnit's own order.
/// </summary>
public sealed class BrowserTestsFirst : ITestCollectionOrderer
{
    private readonly DefaultTestCollectionOrderer _default = new();

    public IEnumerable<ITestCollection> OrderTestCollections(IEnumerable<ITestCollection> testCollections) =>
        _default.OrderTestCollections(testCollections).OrderBy(c => WebView2Tests.Lanes.Contains(c.DisplayName) ? 0 : 1);
}
