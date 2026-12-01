using Memories.Api.Auth;
using Memories.Api.Data;
using Memories.Api.Identity;
using Memories.Api.Storage;
using Microsoft.EntityFrameworkCore;

namespace Memories.Api.Endpoints;

public sealed record PairRequest(string SetupCode, string DeviceName, string PublicKey);
public sealed record GooglePairRequest(string IdToken, string DeviceName, string PublicKey);
public sealed record PairResponse(Guid DeviceId, string DisplayName);

/// <summary>
/// Pairing: a phone proves who its owner is once, then is remembered by its public key.
/// Usually with Google (<c>/pair/google</c>); a one-time setup code (<c>/pair</c>) is the backup way.
/// </summary>
public static class PairingEndpoints
{
    public static void MapPairing(this IEndpointRouteBuilder app)
    {
        app.MapPost("/pair", async (PairRequest body, MemoriesDb db, TimeProvider time, CancellationToken ct) =>
        {
            var deviceName = body.DeviceName?.Trim() ?? "";
            if (deviceName.Length is 0 or > 100 || !DeviceSignature.IsValidPublicKey(body.PublicKey ?? ""))
            {
                return Results.BadRequest(new { error = "A device name and a P-256 public key are needed." });
            }

            var now = time.GetUtcNow();
            var hash = SetupCodes.Hash(body.SetupCode ?? "");
            var code = await db.SetupCodes.FirstOrDefaultAsync(c => c.CodeHash == hash, ct);
            // Same answer for unknown, used and expired codes, so a guess learns nothing.
            if (code is null || code.UsedAt is not null || code.ExpiresAt <= now)
            {
                return Results.BadRequest(new { error = "That setup code is not valid. Ask for a new one." });
            }

            var user = await db.Users.FirstAsync(u => u.Id == code.UserId, ct);
            code.UsedAt = now;
            var device = AddDevice(db, user.Id, deviceName, body.PublicKey!, now);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new PairResponse(device.Id, user.DisplayName));
        });

        // Sign in with Google once on a phone. The address must be on the admin's allow-list. The first time an
        // address signs in, its user and container are made; later phones with the same account join that user.
        app.MapPost("/pair/google", async (GooglePairRequest body, MemoriesDb db, IGoogleIdentity google, IPhotoStore store, TimeProvider time, CancellationToken ct) =>
        {
            var deviceName = body.DeviceName?.Trim() ?? "";
            if (deviceName.Length is 0 or > 100 || !DeviceSignature.IsValidPublicKey(body.PublicKey ?? ""))
            {
                return Results.BadRequest(new { error = "A device name and a P-256 public key are needed." });
            }

            var account = await google.ValidateAsync(body.IdToken ?? "", ct);
            if (account is null || !account.EmailVerified || account.Email.Length == 0)
            {
                return Results.Unauthorized();
            }

            var email = AdminEndpoints.NormaliseEmail(account.Email);
            var allowed = await db.AllowedEmails.FindAsync([email], ct);
            if (allowed is null)
            {
                return Results.Json(new { error = "This Google account has not been added to Memories. Ask the owner to add it." },
                    statusCode: StatusCodes.Status403Forbidden);
            }

            var now = time.GetUtcNow();
            var user = await db.Users.FirstOrDefaultAsync(u => u.GoogleSubject == account.Subject, ct)
                ?? await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
            if (user is null)
            {
                user = await AdminEndpoints.CreateUserAsync(db, store, allowed.DisplayName, email, account.Subject, now, ct);
            }
            else if (user.GoogleSubject is null)
            {
                user.GoogleSubject = account.Subject;
                user.Email ??= email;
            }
            else if (user.GoogleSubject != account.Subject)
            {
                // Same address, different Google account (an address that was deleted and re-created): refuse.
                return Results.Json(new { error = "This Google account does not match the one first used with this address." },
                    statusCode: StatusCodes.Status403Forbidden);
            }

            var device = AddDevice(db, user.Id, deviceName, body.PublicKey!, now);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new PairResponse(device.Id, user.DisplayName));
        });
    }

    private static Device AddDevice(MemoriesDb db, Guid userId, string name, string publicKey, DateTimeOffset now)
    {
        var device = new Device { Id = Guid.NewGuid(), UserId = userId, Name = name, PublicKey = publicKey, PairedAt = now };
        db.Devices.Add(device);
        return device;
    }
}
