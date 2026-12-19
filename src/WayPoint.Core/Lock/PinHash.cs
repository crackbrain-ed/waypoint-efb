using System.Security.Cryptography;
using System.Text;

namespace WayPoint.Core.Lock;

/// <summary>A PIN kept as a salted PBKDF2 hash, never as text.</summary>
public sealed record PinHash(byte[] Salt, byte[] Hash, int Iterations)
{
    public const int IterationCount = 600_000;
    public const int SaltBytes = 16;
    public const int HashBytes = 32;

    /// <summary>4 to 8 ASCII digits, nothing else, no trimming.</summary>
    public static bool IsPin(string? typed) => typed is { Length: >= 4 and <= 8 } && typed.All(c => c is >= '0' and <= '9');

    public static PinHash Create(string pin)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        return new PinHash(salt, Derive(pin, salt, IterationCount), IterationCount);
    }

    public bool Matches(string pin) => CryptographicOperations.FixedTimeEquals(Derive(pin, Salt, Iterations), Hash);

    private static byte[] Derive(string pin, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.ASCII.GetBytes(pin), salt, iterations, HashAlgorithmName.SHA256, HashBytes);

    public override string ToString() => nameof(PinHash);
}
