using System.Security.Cryptography;
using System.Text;

namespace Memories.Api.Auth;

/// <summary>
/// Admin routes (adding users, making setup codes) need the <c>X-Admin-Key</c> header to match the
/// <c>Admin:Key</c> setting (kept in Key Vault in Azure). With no key configured, admin routes are closed.
/// </summary>
public sealed class AdminKeyFilter(IConfiguration config) : IEndpointFilter
{
    public const string Header = "X-Admin-Key";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var expected = config["Admin:Key"];
        var given = context.HttpContext.Request.Headers[Header].ToString();
        if (string.IsNullOrEmpty(expected) || expected.Length < 32 || !Matches(expected, given))
        {
            return Results.Unauthorized();
        }
        return await next(context);
    }

    private static bool Matches(string expected, string given) =>
        CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)),
            SHA256.HashData(Encoding.UTF8.GetBytes(given)));
}
