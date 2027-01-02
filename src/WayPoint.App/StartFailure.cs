using System.Net.Sockets;

namespace WayPoint.App;

/// <summary>A start that can't go on: the splash goes, then the pilot is told why.</summary>
internal static class StartFailure
{
    /// <param name="show">Shows the message; it may wait for the pilot.</param>
    /// <returns>The code the program ends with.</returns>
    public static int Tell(int code, string message, Action<string>? log, ISplash? splash, Action<string> show)
    {
        splash?.End();
        log?.Invoke(message);
        show(message);
        return code;
    }

    /// <summary>What the pilot reads when wayPoint's port can't be had. Null when the failure is none of a port.</summary>
    public static string? OfPort(Exception e, int port) => Cause(e)?.SocketErrorCode switch
    {
        null => null,
        SocketError.AddressAlreadyInUse => $"wayPoint can't start: another program uses port {port}. Close that program or restart the PC, then start wayPoint again.",
        // Windows sets ranges of ports aside, and gives other ranges after a restart.
        _ => $"wayPoint can't start: Windows doesn't let it use port {port}. Restart the PC, then start wayPoint again.",
    };

    /// <summary>The server throws it bare, or inside one or two others.</summary>
    private static SocketException? Cause(Exception? e) => e switch
    {
        null => null,
        SocketException socket => socket,
        AggregateException all => all.InnerExceptions.Select(Cause).FirstOrDefault(c => c is not null),
        _ => Cause(e.InnerException),
    };
}
