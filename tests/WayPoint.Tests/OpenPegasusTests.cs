using System.Net;
using WayPoint.Core.Setup;
using WayPoint.Core.Starting;

namespace WayPoint.Tests;

public sealed class OpenPegasusTests
{
    [Fact]
    public async Task Open_Pegasus_brings_its_window_or_starts_it()
    {
        await using var run = await HandledRun.Start();
        var flown = await run.Fly(() => run.Host.Latest.Pegasus is not null);
        var (status, _) = await run.Host.Post($"/api/flights/{flown.Id}/pegasus/open");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal([ToolId.Pegasus], run.Host.Front.Asked);

        run.Host.Front.Result = FrontResult.NotFound;
        var (refused, body) = await run.Host.Post($"/api/flights/{flown.Id}/pegasus/open");
        Assert.Equal((HttpStatusCode.Conflict, "tool-not-found"), (refused, body.Code()));

        run.Host.Front.Result = FrontResult.Failed;
        var (failed, failedBody) = await run.Host.Post($"/api/flights/{flown.Id}/pegasus/open");
        Assert.Equal((HttpStatusCode.Conflict, "tool-not-started"), (failed, failedBody.Code()));
    }

    [Fact]
    public async Task Open_Pegasus_for_another_flight_is_refused_and_changes_nothing()
    {
        await using var run = await HandledRun.Start();
        await run.Fly(() => run.Host.Latest.Pegasus is not null);
        var (status, body) = await run.Host.Post("/api/flights/not-this-one/pegasus/open");
        Assert.Equal((HttpStatusCode.NotFound, "no-flight"), (status, body.Code()));
        Assert.Empty(run.Host.Front.Asked);
    }
}
