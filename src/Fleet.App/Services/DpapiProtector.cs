using System.Security.Cryptography;
using System.Text;
using Fleet.Presentation;

namespace Fleet.App.Services;

// Windows data protection for the current user: only this Windows account can read the blob.
public sealed class DpapiProtector : ISecretProtector
{
    public string Protect(string plain)
    {
        ArgumentNullException.ThrowIfNull(plain);
        var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(bytes);
    }

    public string Unprotect(string protectedBase64)
    {
        ArgumentNullException.ThrowIfNull(protectedBase64);
        var bytes = ProtectedData.Unprotect(Convert.FromBase64String(protectedBase64), null, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(bytes);
    }
}
