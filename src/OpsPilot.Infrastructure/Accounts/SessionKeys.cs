using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace OpsPilot.Infrastructure.Accounts;

internal static class SessionKeys
{
    private const int KeyBytes = 32;

    public static string New() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(KeyBytes));

    public static byte[] Hash(string key) => SHA256.HashData(Encoding.UTF8.GetBytes(key));
}
