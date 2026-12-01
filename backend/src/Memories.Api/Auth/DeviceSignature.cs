using System.Security.Cryptography;
using System.Text;

namespace Memories.Api.Auth;

/// <summary>
/// How a paired phone proves who it is. The phone keeps a P-256 key in its Android Keystore, usable only after
/// the phone lock. Each request carries:
/// <list type="bullet">
/// <item><c>X-Device-Id</c>: the device id from pairing</item>
/// <item><c>X-Timestamp</c>: Unix time in seconds</item>
/// <item><c>X-Signature</c>: base64 ECDSA-SHA256 signature (DER, as Android produces) of <see cref="StringToSign"/></item>
/// </list>
/// </summary>
public static class DeviceSignature
{
    public const string DeviceHeader = "X-Device-Id";
    public const string TimestampHeader = "X-Timestamp";
    public const string SignatureHeader = "X-Signature";

    /// <summary>How far the phone's clock may be from the server's.</summary>
    public static readonly TimeSpan AllowedSkew = TimeSpan.FromMinutes(5);

    /// <summary>METHOD, path with query, timestamp and the body's SHA-256 (hex), one per line.</summary>
    public static string StringToSign(string method, string pathAndQuery, string timestamp, byte[] body) =>
        $"{method.ToUpperInvariant()}\n{pathAndQuery}\n{timestamp}\n{Convert.ToHexStringLower(SHA256.HashData(body))}";

    /// <summary>True if the key parses as a P-256 public key (SubjectPublicKeyInfo, base64).</summary>
    public static bool IsValidPublicKey(string publicKeyBase64)
    {
        try
        {
            using var ec = ECDsa.Create();
            ec.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKeyBase64), out _);
            return ec.KeySize == 256;
        }
        catch (Exception e) when (e is FormatException or CryptographicException)
        {
            return false;
        }
    }

    public static bool Verify(string publicKeyBase64, string stringToSign, string signatureBase64)
    {
        try
        {
            using var ec = ECDsa.Create();
            ec.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKeyBase64), out _);
            return ec.VerifyData(
                Encoding.UTF8.GetBytes(stringToSign),
                Convert.FromBase64String(signatureBase64),
                HashAlgorithmName.SHA256,
                DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (Exception e) when (e is FormatException or CryptographicException)
        {
            return false;
        }
    }

    /// <summary>True if the timestamp is a number of seconds within <see cref="AllowedSkew"/> of now.</summary>
    public static bool IsFresh(string timestamp, DateTimeOffset now) =>
        long.TryParse(timestamp, out var seconds)
        && Math.Abs(now.ToUnixTimeSeconds() - seconds) <= (long)AllowedSkew.TotalSeconds;
}
