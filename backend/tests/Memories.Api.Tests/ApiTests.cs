using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Memories.Api.Auth;
using Memories.Api.Data;
using Memories.Api.Endpoints;
using Memories.Api.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Memories.Api.Tests;

public sealed class ApiTests : IDisposable
{
    private readonly TestApp _app = new();

    public void Dispose() => _app.Dispose();

    private static UploadRequest Photo(string sha = "") => new(
        "IMG_2026_1128.jpg", "image/jpeg", 4_200_000,
        sha.Length > 0 ? sha : Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)),
        new DateTimeOffset(2026, 11, 28, 18, 42, 0, TimeSpan.FromHours(5.5)));

    // ---- Users and containers ----

    [Fact]
    public async Task A_new_user_gets_their_own_container_straight_away()
    {
        var user = await _app.AddUserAsync("Sujay");

        Assert.Equal(ContainerNames.ForUser(user.UserId), user.Container);
        Assert.Equal(new[] { user.Container }, _app.Store.Containers);
        Assert.Matches("^[A-Z2-9]{5}-[A-Z2-9]{5}$", user.SetupCode);
    }

    [Fact]
    public async Task Two_users_never_share_a_container()
    {
        var a = await _app.AddUserAsync("Sujay");
        var b = await _app.AddUserAsync("Amma");

        Assert.NotEqual(a.Container, b.Container);
        Assert.Equal(2, _app.Store.Containers.Distinct().Count());
    }

    [Fact]
    public async Task Admin_routes_need_the_admin_key()
    {
        var anon = _app.CreateClient();
        var r1 = await anon.PostAsJsonAsync("/admin/users", new NewUserRequest("x"));
        anon.DefaultRequestHeaders.Add(AdminKeyFilter.Header, "wrong");
        var r2 = await anon.PostAsJsonAsync("/admin/users", new NewUserRequest("x"));

        Assert.Equal(HttpStatusCode.Unauthorized, r1.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, r2.StatusCode);
        Assert.Empty(_app.Store.Containers);
    }

    [Fact]
    public async Task Removing_a_user_removes_their_container()
    {
        var user = await _app.AddUserAsync("Guest");
        var r = await _app.Admin().DeleteAsync($"/admin/users/{user.UserId}");

        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
        Assert.Equal(new[] { user.Container }, _app.Store.Deleted);
    }

    // ---- Pairing ----

    [Fact]
    public async Task A_phone_pairs_with_a_setup_code_once()
    {
        var user = await _app.AddUserAsync("Sujay");
        var phone = await _app.PairAsync(user.SetupCode.ToLowerInvariant().Replace("-", " "));

        var again = await _app.CreateClient().PostAsJsonAsync("/pair", new PairRequest(user.SetupCode, "Second", new Phone(_app).PublicKey));

        Assert.NotEqual(Guid.Empty, phone.DeviceId);
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    [Fact]
    public async Task An_expired_or_unknown_setup_code_is_refused()
    {
        var user = await _app.AddUserAsync("Sujay");
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemoriesDb>();
            var code = await db.SetupCodes.SingleAsync();
            code.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }

        var expired = await _app.CreateClient().PostAsJsonAsync("/pair", new PairRequest(user.SetupCode, "Pixel", new Phone(_app).PublicKey));
        var unknown = await _app.CreateClient().PostAsJsonAsync("/pair", new PairRequest("AAAAA-AAAAA", "Pixel", new Phone(_app).PublicKey));

        Assert.Equal(HttpStatusCode.BadRequest, expired.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    [Fact]
    public async Task Pairing_needs_a_real_p256_public_key()
    {
        var user = await _app.AddUserAsync("Sujay");
        var r = await _app.CreateClient().PostAsJsonAsync("/pair", new PairRequest(user.SetupCode, "Pixel", "bm90IGEga2V5"));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task A_second_phone_reaches_the_same_container()
    {
        var user = await _app.AddUserAsync("Sujay");
        var phone1 = await _app.PairAsync(user.SetupCode);
        var more = await _app.Admin().PostAsync($"/admin/users/{user.UserId}/setup-codes", null);
        var code2 = (await more.Content.ReadFromJsonAsync<SetupCodeResponse>())!.SetupCode;
        var phone2 = await _app.PairAsync(code2, "Tablet");

        await phone1.PostAsync("/api/uploads", Photo());
        await phone2.PostAsync("/api/uploads", Photo());

        Assert.All(_app.Store.Links, l => Assert.Equal(user.Container, l.Container));
    }

    // ---- Signed requests ----

    [Fact]
    public async Task A_signed_request_from_a_paired_phone_works()
    {
        var user = await _app.AddUserAsync("Sujay");
        var phone = await _app.PairAsync(user.SetupCode);

        var r = await phone.GetAsync("/api/me");
        var me = await r.Content.ReadFromJsonAsync<MeResponse>();

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(user.UserId, me!.UserId);
        Assert.Equal(phone.DeviceId, me.DeviceId);
    }

    [Fact]
    public async Task Unsigned_wrongly_signed_or_stale_requests_are_refused()
    {
        var user = await _app.AddUserAsync("Sujay");
        var phone = await _app.PairAsync(user.SetupCode);

        var unsigned = await _app.CreateClient().GetAsync("/api/me");
        using var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var wrongKey = await phone.SendAsync(HttpMethod.Get, "/api/me", null, otherKey);
        phone.ClockOffset = TimeSpan.FromMinutes(-10);
        var stale = await phone.GetAsync("/api/me");

        Assert.Equal(HttpStatusCode.Unauthorized, unsigned.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongKey.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, stale.StatusCode);
    }

    [Fact]
    public async Task A_tampered_body_breaks_the_signature()
    {
        var user = await _app.AddUserAsync("Sujay");
        var phone = await _app.PairAsync(user.SetupCode);
        var photo = Photo();

        // Sign one body, send another.
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var signedBytes = await JsonContent.Create(photo).ReadAsByteArrayAsync();
        var sent = await JsonContent.Create(photo with { FileName = "other.jpg" }).ReadAsByteArrayAsync();
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/uploads") { Content = new ByteArrayContent(sent) };
        request.Content.Headers.ContentType = new("application/json");
        request.Headers.Add(DeviceSignature.DeviceHeader, phone.DeviceId.ToString());
        request.Headers.Add(DeviceSignature.TimestampHeader, timestamp);
        request.Headers.Add(DeviceSignature.SignatureHeader, Convert.ToBase64String(
            phone.Sign(DeviceSignature.StringToSign("POST", "/api/uploads", timestamp, signedBytes))));

        var r = await _app.CreateClient().SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task An_unpaired_phone_is_locked_out()
    {
        var user = await _app.AddUserAsync("Sujay");
        var phone = await _app.PairAsync(user.SetupCode);

        var revoke = await phone.DeleteAsync($"/api/devices/{phone.DeviceId}");
        var after = await phone.GetAsync("/api/me");

        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    // ---- Uploads and downloads stay inside the caller's container ----

    [Fact]
    public async Task Upload_links_point_only_at_the_callers_container()
    {
        var a = await _app.AddUserAsync("Sujay");
        var b = await _app.AddUserAsync("Amma");
        var phoneA = await _app.PairAsync(a.SetupCode);
        var phoneB = await _app.PairAsync(b.SetupCode);

        var ra = await (await phoneA.PostAsync("/api/uploads", Photo())).Content.ReadFromJsonAsync<UploadResponse>();
        var rb = await (await phoneB.PostAsync("/api/uploads", Photo())).Content.ReadFromJsonAsync<UploadResponse>();

        Assert.Contains(_app.Store.Links, l => l.Container == a.Container && l.Blob == ContainerNames.OriginalBlob(ra!.PhotoId) && l.Kind == "write");
        Assert.Contains(_app.Store.Links, l => l.Container == b.Container && l.Blob == ContainerNames.OriginalBlob(rb!.PhotoId) && l.Kind == "write");
        Assert.StartsWith($"https://store.test/{a.Container}/originals/", ra!.UploadUrl!.ToString());
    }

    [Fact]
    public async Task A_photo_already_backed_up_is_not_uploaded_again()
    {
        var user = await _app.AddUserAsync("Sujay");
        var phone = await _app.PairAsync(user.SetupCode);
        var photo = Photo();

        var first = await (await phone.PostAsync("/api/uploads", photo)).Content.ReadFromJsonAsync<UploadResponse>();
        await phone.PostAsync($"/api/uploads/{first!.PhotoId}/complete", null);
        var second = await (await phone.PostAsync("/api/uploads", photo)).Content.ReadFromJsonAsync<UploadResponse>();

        Assert.False(first.AlreadyBackedUp);
        Assert.True(second!.AlreadyBackedUp);
        Assert.Equal(first.PhotoId, second.PhotoId);
        Assert.Null(second.UploadUrl);
    }

    [Fact]
    public async Task The_same_photo_from_two_users_is_kept_separately()
    {
        var a = await _app.AddUserAsync("Sujay");
        var b = await _app.AddUserAsync("Amma");
        var phoneA = await _app.PairAsync(a.SetupCode);
        var phoneB = await _app.PairAsync(b.SetupCode);
        var sha = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

        var ra = await (await phoneA.PostAsync("/api/uploads", Photo(sha))).Content.ReadFromJsonAsync<UploadResponse>();
        await phoneA.PostAsync($"/api/uploads/{ra!.PhotoId}/complete", null);
        var rb = await (await phoneB.PostAsync("/api/uploads", Photo(sha))).Content.ReadFromJsonAsync<UploadResponse>();

        Assert.False(rb!.AlreadyBackedUp);
        Assert.NotEqual(ra.PhotoId, rb.PhotoId);
    }

    [Fact]
    public async Task Another_users_photo_cannot_be_read_or_completed()
    {
        var a = await _app.AddUserAsync("Sujay");
        var b = await _app.AddUserAsync("Amma");
        var phoneA = await _app.PairAsync(a.SetupCode);
        var phoneB = await _app.PairAsync(b.SetupCode);

        var ra = await (await phoneA.PostAsync("/api/uploads", Photo())).Content.ReadFromJsonAsync<UploadResponse>();
        await phoneA.PostAsync($"/api/uploads/{ra!.PhotoId}/complete", null);

        var read = await phoneB.GetAsync($"/api/photos/{ra.PhotoId}/original");
        var complete = await phoneB.PostAsync($"/api/uploads/{ra.PhotoId}/complete", null);
        var revoke = await phoneB.DeleteAsync($"/api/devices/{phoneA.DeviceId}");
        var own = await phoneA.GetAsync($"/api/photos/{ra.PhotoId}/original");

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, complete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, revoke.StatusCode);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        Assert.DoesNotContain(_app.Store.Links, l => l.Container == b.Container && l.Kind == "read");
    }

    [Theory]
    [InlineData("doc.pdf", "application/pdf", 10, "Only image/* and video/*")]
    [InlineData("a.jpg", "image/jpeg", 0, "SizeBytes")]
    [InlineData("", "image/jpeg", 10, "FileName")]
    public void Upload_requests_are_checked(string name, string type, long size, string expected)
    {
        var problem = PhotoEndpoints.Validate(new UploadRequest(name, type, size, new string('a', 64), null));
        Assert.NotNull(problem);
        Assert.Contains(expected, problem);
    }
}

public sealed class UnitTests
{
    [Fact]
    public void Container_names_follow_azure_rules()
    {
        for (var i = 0; i < 100; i++)
        {
            var name = ContainerNames.ForUser(Guid.NewGuid());
            Assert.True(ContainerNames.IsValid(name), name);
            Assert.Equal(34, name.Length);
        }
        Assert.False(ContainerNames.IsValid("Has-Capitals"));
        Assert.False(ContainerNames.IsValid("double--hyphen"));
        Assert.False(ContainerNames.IsValid("-starts-with-hyphen"));
    }

    [Fact]
    public void Setup_codes_match_however_they_are_typed()
    {
        var code = SetupCodes.New();
        Assert.Equal(SetupCodes.Hash(code), SetupCodes.Hash(code.ToLowerInvariant().Replace("-", " ")));
        Assert.NotEqual(SetupCodes.Hash(code), SetupCodes.Hash(SetupCodes.New()));
    }

    [Fact]
    public void Timestamps_older_than_five_minutes_are_stale()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.True(DeviceSignature.IsFresh(now.ToUnixTimeSeconds().ToString(), now));
        Assert.True(DeviceSignature.IsFresh(now.AddMinutes(-4).ToUnixTimeSeconds().ToString(), now));
        Assert.False(DeviceSignature.IsFresh(now.AddMinutes(-6).ToUnixTimeSeconds().ToString(), now));
        Assert.False(DeviceSignature.IsFresh("soon", now));
    }
}
