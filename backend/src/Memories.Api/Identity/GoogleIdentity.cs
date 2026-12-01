using Google.Apis.Auth;

namespace Memories.Api.Identity;

/// <summary>What Google vouches for in a sign-in.</summary>
public sealed record GoogleAccount(string Subject, string Email, bool EmailVerified, string? Name);

/// <summary>Checks a Google ID token from the phone's "Sign in with Google".</summary>
public interface IGoogleIdentity
{
    /// <summary>The account, or null if the token is not a valid, current Google token meant for Memories.</summary>
    Task<GoogleAccount?> ValidateAsync(string idToken, CancellationToken ct);
}

/// <summary>
/// Verifies the token's signature against Google's published keys, its expiry, its issuer, and that it was issued
/// for Memories: the audience must be one of the client ids in <c>Google:ClientIds</c>. On Android the app asks for
/// the token with the <em>web</em> client id (Credential Manager's serverClientId), so that is the id to list.
/// </summary>
public sealed class GoogleIdentity(IConfiguration config) : IGoogleIdentity
{
    public async Task<GoogleAccount?> ValidateAsync(string idToken, CancellationToken ct)
    {
        var audiences = config.GetSection("Google:ClientIds").Get<string[]>() ?? [];
        if (audiences.Length == 0 || string.IsNullOrWhiteSpace(idToken))
        {
            return null; // Google sign-in is off until a client id is configured.
        }
        try
        {
            var payload = await GoogleJsonWebSignature.ValidateAsync(idToken, new GoogleJsonWebSignature.ValidationSettings
            {
                Audience = audiences,
                IssuedAtClockTolerance = TimeSpan.FromMinutes(5),
                ExpirationTimeClockTolerance = TimeSpan.FromMinutes(1),
            });
            return new GoogleAccount(payload.Subject, payload.Email ?? "", payload.EmailVerified, payload.Name);
        }
        catch (InvalidJwtException)
        {
            return null;
        }
    }
}
