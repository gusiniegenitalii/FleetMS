using System.Security.Cryptography;
using System.Text;
using Isopoh.Cryptography.Argon2;

namespace Fleet.Presentation;

// Password hashes: argon2id, 19456 KiB of memory, 2 passes, 1 lane, 16-byte salt, 32-byte hash, PHC string.
public static class Passwords
{
    public const int MemoryKiB = 19456;
    public const int TimeCost = 2;
    public const int Parallelism = 1;
    public const int SaltLength = 16;
    public const int HashLength = 32;

    private static readonly Lazy<string> Dummy = new(() => Hash("a password nobody has"));

    // A valid hash with the production parameters; checking a password against it costs as much as a real check.
    public static string DummyHash => Dummy.Value;

    public static string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var config = new Argon2Config
        {
            Type = Argon2Type.HybridAddressing,
            Version = Argon2Version.Nineteen,
            TimeCost = TimeCost,
            MemoryCost = MemoryKiB,
            Lanes = Parallelism,
            Threads = Parallelism,
            Password = Encoding.UTF8.GetBytes(password),
            Salt = RandomNumberGenerator.GetBytes(SaltLength),
            HashLength = HashLength,
        };
        return Argon2.Hash(config);
    }

    // The parameters are read from the stored string, so hashes made with other parameters still verify.
    public static bool Verify(string encoded, string password)
    {
        ArgumentNullException.ThrowIfNull(encoded);
        ArgumentNullException.ThrowIfNull(password);
        var config = new Argon2Config { Password = Encoding.UTF8.GetBytes(password), Threads = Parallelism };
        return Argon2.Verify(encoded, config);
    }
}
