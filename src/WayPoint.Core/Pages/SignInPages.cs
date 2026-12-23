namespace WayPoint.Core.Pages;

/// <summary>
/// Pages of a sign-in that are not the form with the password: the two-factor step, a forgotten password, a choice of
/// account. While the pilot is on one, wayPoint waits; it never takes the window back to its start page from there.
/// </summary>
public static class SignInPages
{
    private static readonly string[] Paths =
    [
        "/two-factor-challenge", "/forgot-password", "/reset-password", "/password/reset", "/password/email", "/login",
        "/sign-in", "/signin", "/verify-email", "/email/verify", "/confirm-password", "/user/confirm-password",
    ];

    /// <summary>Whether <paramref name="address"/> is a step of signing in, by its address or by a sign-in field on it.</summary>
    /// <param name="hosts">Where the site signs the pilot in and nothing else is: every page there is a step of it.</param>
    public static bool Is(Uri? address, bool signInField = false, IReadOnlyList<string>? hosts = null)
    {
        if (signInField) return true;
        if (address is not { IsAbsoluteUri: true }) return false;
        if (hosts?.Contains(address.Host, StringComparer.OrdinalIgnoreCase) == true) return true;
        return Is(address.AbsolutePath);
    }

    /// <summary>The same, by the path alone.</summary>
    public static bool Is(string? path) => path is not null
        && Paths.Any(p => path.Equals(p, StringComparison.OrdinalIgnoreCase) || path.StartsWith(p + "/", StringComparison.OrdinalIgnoreCase));
}
