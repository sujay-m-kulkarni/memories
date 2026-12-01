using Memories.Api.Auth;
using Memories.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Memories.Api.Endpoints;

public sealed record PairRequest(string SetupCode, string DeviceName, string PublicKey);
public sealed record PairResponse(Guid DeviceId, string DisplayName);

/// <summary>Pairing: a phone trades a one-time setup code for a device record holding its public key.</summary>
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
            var device = new Device
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                Name = deviceName,
                PublicKey = body.PublicKey!,
                PairedAt = now,
            };
            db.Devices.Add(device);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new PairResponse(device.Id, user.DisplayName));
        });
    }
}
