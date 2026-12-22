using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: TestCollectionOrderer("WayPoint.Tests.BrowserTestsFirst", "WayPoint.Tests")]

namespace WayPoint.Tests;

/// <summary>
/// The WebView2 collection starts first. Its tests run one at a time, so they are the longest chain of the run: started
/// first, the other tests run beside it on the other cores; started later, the run waits that much longer for its end.
/// The other collections keep xUnit's own order.
/// </summary>
public sealed class BrowserTestsFirst : ITestCollectionOrderer
{
    private readonly DefaultTestCollectionOrderer _default = new();

    public IEnumerable<ITestCollection> OrderTestCollections(IEnumerable<ITestCollection> testCollections) =>
        _default.OrderTestCollections(testCollections).OrderBy(c => c.DisplayName == WebView2Tests.Name ? 0 : 1);
}
