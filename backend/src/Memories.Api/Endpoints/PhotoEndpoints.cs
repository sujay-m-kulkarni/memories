using System.Text.RegularExpressions;
using Memories.Api.Auth;
using Memories.Api.Data;
using Memories.Api.Storage;
using Microsoft.EntityFrameworkCore;

namespace Memories.Api.Endpoints;

public sealed record MeResponse(Guid UserId, string DisplayName, Guid DeviceId, int PhotoCount);
public sealed record UploadRequest(string FileName, string ContentType, long SizeBytes, string Sha256, DateTimeOffset? TakenAt);
public sealed record UploadResponse(Guid PhotoId, Uri? UploadUrl, bool AlreadyBackedUp);
public sealed record LinkResponse(Uri Url, DateTimeOffset ExpiresAt);

/// <summary>Signed routes for a paired phone. Every query is limited to the caller's own user and container.</summary>
public static partial class PhotoEndpoints
{
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(15);
    private const long MaxFileBytes = 4L * 1024 * 1024 * 1024; // 4 GB, enough for long phone videos

    public static void MapPhotos(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/me", async (HttpContext http, MemoriesDb db, CancellationToken ct) =>
        {
            var caller = http.Caller();
            var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == caller.UserId, ct);
            var count = await db.Photos.CountAsync(p => p.UserId == caller.UserId && p.Uploaded, ct);
            return Results.Ok(new MeResponse(user.Id, user.DisplayName, caller.DeviceId, count));
        });

        // Step 1 of a backup: say what is coming. Returns a link that can write only this one file, in
        // only this user's container, for 15 minutes. A file already backed up (same SHA-256) is skipped.
        api.MapPost("/uploads", async (UploadRequest body, HttpContext http, MemoriesDb db, IPhotoStore store, TimeProvider time, CancellationToken ct) =>
        {
            var caller = http.Caller();
            var problem = Validate(body);
            if (problem is not null)
            {
                return Results.BadRequest(new { error = problem });
            }

            var sha = body.Sha256.ToLowerInvariant();
            var existing = await db.Photos.FirstOrDefaultAsync(p => p.UserId == caller.UserId && p.Sha256 == sha, ct);
            if (existing is { Uploaded: true })
            {
                return Results.Ok(new UploadResponse(existing.Id, null, AlreadyBackedUp: true));
            }

            var photo = existing ?? new Photo
            {
                Id = Guid.NewGuid(),
                UserId = caller.UserId,
                Sha256 = sha,
                CreatedAt = time.GetUtcNow(),
            };
            photo.FileName = Path.GetFileName(body.FileName.Trim());
            photo.ContentType = body.ContentType;
            photo.SizeBytes = body.SizeBytes;
            photo.TakenAt = body.TakenAt;
            if (existing is null)
            {
                db.Photos.Add(photo);
            }
            await db.SaveChangesAsync(ct);

            var url = await store.UploadLinkAsync(caller.Container, ContainerNames.OriginalBlob(photo.Id), LinkLifetime, ct);
            return Results.Ok(new UploadResponse(photo.Id, url, AlreadyBackedUp: false));
        });

        // Step 2: the phone says the file is in. (Thumbnails and EXIF come from a Function in a later step.)
        api.MapPost("/uploads/{photoId:guid}/complete", async (Guid photoId, HttpContext http, MemoriesDb db, CancellationToken ct) =>
        {
            var caller = http.Caller();
            var photo = await db.Photos.FirstOrDefaultAsync(p => p.Id == photoId && p.UserId == caller.UserId, ct);
            if (photo is null)
            {
                return Results.NotFound();
            }
            photo.Uploaded = true;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        api.MapGet("/photos/{photoId:guid}/original", async (Guid photoId, HttpContext http, MemoriesDb db, IPhotoStore store, TimeProvider time, CancellationToken ct) =>
        {
            var caller = http.Caller();
            // Another user's photo id answers exactly like a missing one.
            var photo = await db.Photos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == photoId && p.UserId == caller.UserId && p.Uploaded, ct);
            if (photo is null)
            {
                return Results.NotFound();
            }
            var url = await store.DownloadLinkAsync(caller.Container, ContainerNames.OriginalBlob(photo.Id), LinkLifetime, ct);
            return Results.Ok(new LinkResponse(url, time.GetUtcNow().Add(LinkLifetime)));
        });

        // Unpair a phone (for example a lost one, from another paired phone). Only the caller's own devices.
        api.MapDelete("/devices/{deviceId:guid}", async (Guid deviceId, HttpContext http, MemoriesDb db, TimeProvider time, CancellationToken ct) =>
        {
            var caller = http.Caller();
            var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId && d.UserId == caller.UserId, ct);
            if (device is null)
            {
                return Results.NotFound();
            }
            device.RevokedAt ??= time.GetUtcNow();
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    internal static string? Validate(UploadRequest body)
    {
        if (string.IsNullOrWhiteSpace(body.FileName) || body.FileName.Length > 255)
        {
            return "FileName must be 1–255 characters.";
        }
        if (string.IsNullOrWhiteSpace(body.ContentType) || !MediaType().IsMatch(body.ContentType))
        {
            return "Only image/* and video/* files are backed up.";
        }
        if (body.SizeBytes is <= 0 or > MaxFileBytes)
        {
            return "SizeBytes must be between 1 byte and 4 GB.";
        }
        if (body.Sha256 is null || !Sha256Hex().IsMatch(body.Sha256))
        {
            return "Sha256 must be 64 hex characters.";
        }
        return null;
    }

    [GeneratedRegex("^(image|video)/[a-z0-9.+-]{1,80}$", RegexOptions.IgnoreCase)]
    private static partial Regex MediaType();

    [GeneratedRegex("^[0-9a-fA-F]{64}$")]
    private static partial Regex Sha256Hex();
}
