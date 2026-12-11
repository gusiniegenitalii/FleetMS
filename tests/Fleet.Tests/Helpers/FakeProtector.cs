using System.Security.Cryptography;
using System.Text;
using Fleet.Presentation;

namespace Fleet.Tests.Helpers;

// Reversible stand-in for DPAPI: a blob that is not base64 or not ours is rejected like a foreign DPAPI blob.
public sealed class FakeProtector : ISecretProtector
{
    public string Protect(string plain) => Convert.ToBase64String(Encoding.UTF8.GetBytes("p:" + plain));

    public string Unprotect(string protectedBase64)
    {
        var text = Encoding.UTF8.GetString(Convert.FromBase64String(protectedBase64));
        return text.StartsWith("p:", StringComparison.Ordinal) ? text[2..] : throw new CryptographicException("Not our blob.");
    }
}
