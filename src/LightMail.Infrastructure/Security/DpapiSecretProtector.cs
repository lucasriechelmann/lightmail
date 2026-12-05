using System.Security.Cryptography;
using System.Text;
using LightMail.Core.Contracts;

namespace LightMail.Infrastructure.Security;

public sealed class DpapiSecretProtector : ISecretProtector
{
    private const string Prefix = "DPAPI1:";
    private static readonly byte[] Entropy = "LightMail.DPAPI.v1.Entropy"u8.ToArray();

    public string Protect(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext))
        {
            return string.Empty;
        }

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Windows DPAPI protection is only supported on Windows.");
        }

        var rawBytes = Encoding.UTF8.GetBytes(plaintext);
        var encrypted = ProtectedData.Protect(rawBytes, Entropy, DataProtectionScope.CurrentUser);
        return $"{Prefix}{Convert.ToBase64String(encrypted)}";
    }

    public string Unprotect(string protectedPayload)
    {
        if (string.IsNullOrEmpty(protectedPayload))
        {
            return string.Empty;
        }

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Windows DPAPI unprotection is only supported on Windows.");
        }

        if (!protectedPayload.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new CryptographicException("Credential payload is missing the expected DPAPI prefix.");
        }

        var encrypted = Convert.FromBase64String(protectedPayload[Prefix.Length..]);
        var decrypted = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(decrypted);
    }
}
