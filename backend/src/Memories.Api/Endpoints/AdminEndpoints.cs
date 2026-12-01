using Memories.Api.Auth;
using Memories.Api.Data;
using Memories.Api.Storage;
using Microsoft.EntityFrameworkCore;

namespace Memories.Api.Endpoints;

public sealed record NewUserRequest(string DisplayName);
public sealed record NewUserResponse(Guid UserId, string Container, string SetupCode, DateTimeOffset SetupCodeExpiresAt);
public sealed record SetupCodeResponse(string SetupCode, DateTimeOffset ExpiresAt);
public sealed record AllowEmailRequest(string Email, string DisplayName);
public sealed record AllowedEmailResponse(string Email, string DisplayName, DateTimeOffset AddedAt);

/// <summary>Adding and removing users. Each new user gets their own container straight away.</summary>
public static class AdminEndpoints
{
    public static void MapAdmin(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/admin").AddEndpointFilter<AdminKeyFilter>();

        admin.MapPost("/users", async (NewUserRequest body, MemoriesDb db, IPhotoStore store, TimeProvider time, CancellationToken ct) =>
        {
            var name = body.DisplayName?.Trim() ?? "";
            if (name.Length is 0 or > 100)
            {
                return Results.BadRequest(new { error = "DisplayName must be 1–100 characters." });
            }

            var now = time.GetUtcNow();
            var user = await CreateUserAsync(db, store, name, email: null, googleSubject: null, now, ct);
            var (code, expires) = AddSetupCode(db, user.Id, now);
            await db.SaveChangesAsync(ct);

            return Results.Created($"/admin/users/{user.Id}", new NewUserResponse(user.Id, user.Container, code, expires));
        });

        admin.MapPost("/users/{userId:guid}/setup-codes", async (Guid userId, MemoriesDb db, TimeProvider time, CancellationToken ct) =>
        {
            if (!await db.Users.AnyAsync(u => u.Id == userId, ct))
            {
                return Results.NotFound();
            }
            var (code, expires) = AddSetupCode(db, userId, time.GetUtcNow());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new SetupCodeResponse(code, expires));
        });

        // The Gmail allow-list: only these addresses can sign in with Google. Their container is made on first sign-in.
        admin.MapGet("/allowed-emails", async (MemoriesDb db, CancellationToken ct) =>
            Results.Ok((await db.AllowedEmails.AsNoTracking().ToListAsync(ct))
                .OrderBy(a => a.Email)
                .Select(a => new AllowedEmailResponse(a.Email, a.DisplayName, a.AddedAt))));

        admin.MapPost("/allowed-emails", async (AllowEmailRequest body, MemoriesDb db, TimeProvider time, CancellationToken ct) =>
        {
            var email = NormaliseEmail(body.Email);
            var name = body.DisplayName?.Trim() ?? "";
            if (email.Length is < 3 or > 254 || !email.Contains('@') || name.Length is 0 or > 100)
            {
                return Results.BadRequest(new { error = "An email address and a display name (1–100 characters) are needed." });
            }
            var entry = await db.AllowedEmails.FindAsync([email], ct);
            if (entry is null)
            {
                entry = new AllowedEmail { Email = email, AddedAt = time.GetUtcNow() };
                db.AllowedEmails.Add(entry);
            }
            entry.DisplayName = name;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new AllowedEmailResponse(entry.Email, entry.DisplayName, entry.AddedAt));
        });

        // Stops new phones signing in with this address. Already paired phones keep working until unpaired.
        admin.MapDelete("/allowed-emails/{email}", async (string email, MemoriesDb db, CancellationToken ct) =>
        {
            var entry = await db.AllowedEmails.FindAsync([NormaliseEmail(email)], ct);
            if (entry is null)
            {
                return Results.NotFound();
            }
            db.AllowedEmails.Remove(entry);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        admin.MapDelete("/users/{userId:guid}", async (Guid userId, MemoriesDb db, IPhotoStore store, CancellationToken ct) =>
        {
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
            if (user is null)
            {
                return Results.NotFound();
            }
            // Removing a user removes their container and everything in it (soft delete in Azure keeps it for a while).
            await store.DeleteContainerAsync(user.Container, ct);
            db.Users.Remove(user);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    /// <summary>Makes a user and their own container. Container first: if storage fails, no user points at a missing one.</summary>
    internal static async Task<User> CreateUserAsync(MemoriesDb db, IPhotoStore store, string displayName, string? email, string? googleSubject, DateTimeOffset now, CancellationToken ct)
    {
        var user = new User { Id = Guid.NewGuid(), DisplayName = displayName, Email = email, GoogleSubject = googleSubject, CreatedAt = now };
        user.Container = ContainerNames.ForUser(user.Id);
        await store.CreateContainerAsync(user.Container, ct);
        db.Users.Add(user);
        return user;
    }

    /// <summary>Lower-case and trimmed; Gmail addresses are matched without regard to case.</summary>
    internal static string NormaliseEmail(string? email) => (email ?? "").Trim().ToLowerInvariant();

    internal static (string Code, DateTimeOffset ExpiresAt) AddSetupCode(MemoriesDb db, Guid userId, DateTimeOffset now)
    {
        var code = SetupCodes.New();
        var expires = now.Add(SetupCodes.Lifetime);
        db.SetupCodes.Add(new SetupCode { Id = Guid.NewGuid(), UserId = userId, CodeHash = SetupCodes.Hash(code), ExpiresAt = expires });
        return (code, expires);
    }
}
