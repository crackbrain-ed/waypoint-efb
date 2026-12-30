using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;

namespace WayPoint.App;

/// <param name="Code">Null when it worked.</param>
/// <param name="Fix">One line the pilot can act on, or null.</param>
public sealed record ListenResult(bool Ok, string? Code, string? Message, string? Fix);

/// <summary>
/// The second listener, for phones and tablets: a whole second web app on one private address. It is started and stopped
/// alone, and the PC's listener is never touched. Starting never throws: every failure is a result.
/// </summary>
public sealed class PhoneListener(Func<IPEndPoint, WebApplication> build, Action<string> log) : IAsyncDisposable
{
    private readonly SemaphoreSlim _one = new(1, 1);
    private WebApplication? _app;
    private IPEndPoint? _asked;
    private volatile IPEndPoint? _serving;

    /// <summary>The endpoint that is really bound, which a test that asked for port 0 reads.</summary>
    public IPEndPoint? Serving => _serving;

    internal const string SwitchOn = "Switch phone access on again.";

    public async Task<ListenResult> StartAsync(IPEndPoint at)
    {
        await _one.WaitAsync();
        try
        {
            if (_app is not null && Equals(_asked, at)) return new ListenResult(true, null, null, null);
            WebApplication? fresh = null;
            try
            {
                fresh = build(at);
                await fresh.StartAsync();
                var bound = fresh.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
                var uri = new Uri(bound);
                var serving = new IPEndPoint(IPAddress.Parse(uri.Host), uri.Port);
                // The old one goes only after the new one stands: a failed change leaves it serving.
                var old = _app;
                (_app, _asked, _serving) = (fresh, at, serving);
                if (old is not null) await Close(old);
                return new ListenResult(true, null, null, null);
            }
            catch (Exception e)
            {
                if (fresh is not null) await Close(fresh);
                return Failed(e, at);
            }
        }
        finally { _one.Release(); }
    }

    /// <summary>Idempotent. A failure is logged, never thrown.</summary>
    public async Task CloseAsync()
    {
        await _one.WaitAsync();
        try
        {
            var old = _app;
            (_app, _asked, _serving) = (null, null, null);
            if (old is not null) await Close(old);
        }
        finally { _one.Release(); }
    }

    public ValueTask DisposeAsync() => new(CloseAsync());

    private async Task Close(WebApplication app)
    {
        try
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
        catch (Exception e)
        {
            log($"The phone listener didn't stop cleanly: {e.GetType().Name}");
        }
    }

    private ListenResult Failed(Exception e, IPEndPoint at)
    {
        log($"The phone listener can't start on {at}: {e.GetType().Name}: {e.Message}");
        var where = $"{at.Address}:{at.Port}";
        // Kestrel wraps its address-in-use error in an IOException; a missing address arrives as the bare socket error.
        if (e is IOException)
            return new ListenResult(false, "phone-unavailable",
                $"Phones can't reach wayPoint at {where}: another program uses port {at.Port}.", "Start wayPoint with another --port.");
        if (e is SocketException { SocketErrorCode: SocketError.AddressNotAvailable } || e.InnerException is SocketException { SocketErrorCode: SocketError.AddressNotAvailable })
            return new ListenResult(false, "phone-unavailable", $"Phones can't reach wayPoint at {where}: this PC no longer has that address.", SwitchOn);
        return new ListenResult(false, "phone-unavailable", $"Phones can't reach wayPoint at {where}: {e.Message}", null);
    }
}
