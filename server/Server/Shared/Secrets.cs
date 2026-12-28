using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Server.Shared;

/// <summary>
/// Sessions, access tokens and invites. The database only stores their hashes, so a
/// leaked database doesn't contain usable secrets.
/// </summary>
public static class Secrets
{
    private const int LengthInBytes = 32;

    public static string Create()
    {
        var bytes = RandomNumberGenerator.GetBytes(LengthInBytes);

        return Base64Url.EncodeToString(bytes);
    }

    // SHA-256 is enough, unlike for passwords, because the secrets are random.
    public static byte[] Hash(string secret)
    {
        return SHA256.HashData(Encoding.UTF8.GetBytes(secret));
    }
}
