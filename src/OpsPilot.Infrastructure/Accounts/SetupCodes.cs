using System.Security.Cryptography;

namespace OpsPilot.Infrastructure.Accounts;

internal static class SetupCodes
{
    // No characters that look alike. 20 of 31 give 99 bits, so a plain hash is enough.
    private const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
    private const int Length = 20;
    private const int GroupLength = 5;

    public static string New() =>
        string.Join('-', RandomNumberGenerator.GetString(Alphabet, Length).Chunk(GroupLength).Select(x => new string(x)));

    public static byte[] Hash(string code) =>
        SessionKeys.Hash(string.Concat(code.Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant());
}
