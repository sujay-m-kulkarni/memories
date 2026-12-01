using Memories.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Memories.Api.Auth;

/// <summary>Who is calling: worked out only from the verified device signature, never from the request body.</summary>
public sealed record Caller(Guid UserId, Guid DeviceId, string Container);

/// <summary>
/// Guards every route under <c>/api</c>: the request must be signed by a paired, not-revoked phone.
/// On success the <see cref="Caller"/> is stored for the endpoints; otherwise 401 with no detail.
/// </summary>
public sealed class DeviceAuthMiddleware(RequestDelegate next)
{
    public const string ItemKey = "memories.caller";

    public async Task InvokeAsync(HttpContext http, MemoriesDb db, TimeProvider time)
    {
        if (!http.Request.Path.StartsWithSegments("/api"))
        {
            await next(http);
            return;
        }

        var caller = await AuthenticateAsync(http, db, time);
        if (caller is null)
        {
            http.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }
        http.Items[ItemKey] = caller;
        await next(http);
    }

    private static async Task<Caller?> AuthenticateAsync(HttpContext http, MemoriesDb db, TimeProvider time)
    {
        var headers = http.Request.Headers;
        string deviceIdText = headers[DeviceSignature.DeviceHeader].ToString();
        string timestamp = headers[DeviceSignature.TimestampHeader].ToString();
        string signature = headers[DeviceSignature.SignatureHeader].ToString();
        if (!Guid.TryParse(deviceIdText, out var deviceId) || signature.Length == 0)
        {
            return null;
        }
        if (!DeviceSignature.IsFresh(timestamp, time.GetUtcNow()))
        {
            return null;
        }

        // Read the body for the signature, then rewind it for the endpoint.
        http.Request.EnableBuffering();
        using var buffer = new MemoryStream();
        await http.Request.Body.CopyToAsync(buffer, http.RequestAborted);
        http.Request.Body.Position = 0;

        var device = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == deviceId, http.RequestAborted);
        if (device is null || device.RevokedAt is not null)
        {
            return null;
        }

        var pathAndQuery = http.Request.Path.Value + http.Request.QueryString.Value;
        var toSign = DeviceSignature.StringToSign(http.Request.Method, pathAndQuery, timestamp, buffer.ToArray());
        if (!DeviceSignature.Verify(device.PublicKey, toSign, signature))
        {
            return null;
        }

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == device.UserId, http.RequestAborted);
        return user is null ? null : new Caller(user.Id, device.Id, user.Container);
    }
}

public static class CallerExtensions
{
    /// <summary>The verified caller. Only valid inside <c>/api</c> routes.</summary>
    public static Caller Caller(this HttpContext http) =>
        http.Items[DeviceAuthMiddleware.ItemKey] as Caller
        ?? throw new InvalidOperationException("No verified caller: this route must be under /api.");
}
