using Memories.Api.Auth;
using Memories.Api.Data;
using Memories.Api.Storage;
using Microsoft.EntityFrameworkCore;

namespace Memories.Api.Endpoints;

public sealed record NewUserRequest(string DisplayName);
public sealed record NewUserResponse(Guid UserId, string Container, string SetupCode, DateTimeOffset SetupCodeExpiresAt);
public sealed record SetupCodeResponse(string SetupCode, DateTimeOffset ExpiresAt);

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
            var user = new User { Id = Guid.NewGuid(), DisplayName = name, CreatedAt = now };
            user.Container = ContainerNames.ForUser(user.Id);

            // Container first: if storage fails, no user record points at a missing container.
            await store.CreateContainerAsync(user.Container, ct);
            db.Users.Add(user);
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

    internal static (string Code, DateTimeOffset ExpiresAt) AddSetupCode(MemoriesDb db, Guid userId, DateTimeOffset now)
    {
        var code = SetupCodes.New();
        var expires = now.Add(SetupCodes.Lifetime);
        db.SetupCodes.Add(new SetupCode { Id = Guid.NewGuid(), UserId = userId, CodeHash = SetupCodes.Hash(code), ExpiresAt = expires });
        return (code, expires);
    }
}
