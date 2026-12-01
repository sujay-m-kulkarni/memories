using System.Security.Cryptography;
using System.Text;

namespace Memories.Api.Auth;

/// <summary>One-time pairing codes: 10 characters, easy to read aloud (no 0/O or 1/I/L), shown as XXXXX-XXXXX.</summary>
public static class SetupCodes
{
    private const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ"; // 31 characters
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    public static string New()
    {
        var chars = new char[10];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }
        return new string(chars, 0, 5) + "-" + new string(chars, 5, 5);
    }

    /// <summary>Upper-case, without spaces or hyphens, so "abcde-fghjk" and "ABCDE FGHJK" match.</summary>
    public static string Normalise(string code) =>
        new(code.ToUpperInvariant().Where(c => c is not ('-' or ' ')).ToArray());

    public static string Hash(string code) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Normalise(code))));
}
