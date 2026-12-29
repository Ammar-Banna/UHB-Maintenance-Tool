using System.Security.Cryptography;

namespace UhbTool.Core;

/// <summary>Stores the tool password as "iterations.salt.hash".</summary>
public static class PasswordHash
{
    public const int MinimumLength = 8;
    private const int Iterations = 600_000;

    public static string Create(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Derive(password, salt, Iterations);
        return $"{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string password, string stored)
    {
        try
        {
            if (stored.Split('.') is not [var iterations, var salt, var expected]) return false;
            var actual = Derive(password, Convert.FromBase64String(salt), int.Parse(iterations));
            return CryptographicOperations.FixedTimeEquals(actual, Convert.FromBase64String(expected));
        }
        catch (Exception e) when (e is FormatException or ArgumentException or OverflowException)
        {
            return false;
        }
    }

    private static byte[] Derive(string password, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, 32);
}
