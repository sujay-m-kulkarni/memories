using System.Net;
using System.Net.Http.Json;
using Memories.Api.Endpoints;
using Memories.Api.Identity;
using Memories.Api.Storage;

namespace Memories.Api.Tests;

public sealed class GoogleSignInTests : IDisposable
{
    private readonly TestApp _app = new();

    public void Dispose() => _app.Dispose();

    private void Token(string token, string email, string subject, bool verified = true) =>
        _app.Google.Tokens[token] = new GoogleAccount(subject, email, verified, "Google Name");

    [Fact]
    public async Task An_approved_gmail_signs_in_and_gets_its_own_container()
    {
        await _app.AllowAsync("Sujay.Kulkarni@gmail.com", "Sujay");
        Token("t1", "sujay.kulkarni@gmail.com", "sub-1");

        var (r, phone) = await _app.PairWithGoogleAsync("t1");
        var me = await (await phone.GetAsync("/api/me")).Content.ReadFromJsonAsync<MeResponse>();

        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("Sujay", me!.DisplayName);
        Assert.Equal(new[] { ContainerNames.ForUser(me.UserId) }, _app.Store.Containers);
    }

    [Fact]
    public async Task A_gmail_not_on_the_list_is_turned_away_and_gets_nothing()
    {
        Token("t1", "stranger@gmail.com", "sub-x");

        var (r, _) = await _app.PairWithGoogleAsync("t1");

        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.Empty(_app.Store.Containers);
    }

    [Fact]
    public async Task Invalid_tokens_and_unverified_emails_are_refused()
    {
        await _app.AllowAsync("amma@gmail.com", "Amma");
        Token("unverified", "amma@gmail.com", "sub-2", verified: false);

        var (bad, _) = await _app.PairWithGoogleAsync("not-a-google-token");
        var (unverified, _) = await _app.PairWithGoogleAsync("unverified");

        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unverified.StatusCode);
        Assert.Empty(_app.Store.Containers);
    }

    [Fact]
    public async Task A_second_phone_with_the_same_account_joins_the_same_user()
    {
        await _app.AllowAsync("sujay@gmail.com", "Sujay");
        Token("phone1", "sujay@gmail.com", "sub-1");
        Token("phone2", "SUJAY@gmail.com", "sub-1");

        var (_, p1) = await _app.PairWithGoogleAsync("phone1");
        var (_, p2) = await _app.PairWithGoogleAsync("phone2", "Tablet");
        var me1 = await (await p1.GetAsync("/api/me")).Content.ReadFromJsonAsync<MeResponse>();
        var me2 = await (await p2.GetAsync("/api/me")).Content.ReadFromJsonAsync<MeResponse>();

        Assert.Equal(me1!.UserId, me2!.UserId);
        Assert.NotEqual(me1.DeviceId, me2.DeviceId);
        Assert.Single(_app.Store.Containers);
    }

    [Fact]
    public async Task Two_approved_people_get_separate_containers()
    {
        await _app.AllowAsync("sujay@gmail.com", "Sujay");
        await _app.AllowAsync("amma@gmail.com", "Amma");
        Token("a", "sujay@gmail.com", "sub-a");
        Token("b", "amma@gmail.com", "sub-b");

        var (_, pa) = await _app.PairWithGoogleAsync("a");
        var (_, pb) = await _app.PairWithGoogleAsync("b");
        await pa.PostAsync("/api/uploads", new UploadRequest("a.jpg", "image/jpeg", 10, new string('a', 64), null));
        await pb.PostAsync("/api/uploads", new UploadRequest("b.jpg", "image/jpeg", 10, new string('b', 64), null));

        Assert.Equal(2, _app.Store.Containers.Distinct().Count());
        Assert.Equal(2, _app.Store.Links.Select(l => l.Container).Distinct().Count());
    }

    [Fact]
    public async Task Taking_an_email_off_the_list_stops_new_phones_but_not_paired_ones()
    {
        await _app.AllowAsync("guest@gmail.com", "Guest");
        Token("t", "guest@gmail.com", "sub-g");
        var (_, paired) = await _app.PairWithGoogleAsync("t");

        var removed = await _app.Admin().DeleteAsync("/admin/allowed-emails/Guest@gmail.com");
        var (newPhone, _) = await _app.PairWithGoogleAsync("t", "New phone");
        var stillWorks = await paired.GetAsync("/api/me");

        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, newPhone.StatusCode);
        Assert.Equal(HttpStatusCode.OK, stillWorks.StatusCode);
    }

    [Fact]
    public async Task A_recreated_google_account_with_the_same_address_is_refused()
    {
        await _app.AllowAsync("sujay@gmail.com", "Sujay");
        Token("old", "sujay@gmail.com", "sub-old");
        Token("new", "sujay@gmail.com", "sub-new");

        await _app.PairWithGoogleAsync("old");
        var (r, _) = await _app.PairWithGoogleAsync("new");

        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.Single(_app.Store.Containers);
    }

    [Fact]
    public async Task The_allow_list_needs_the_admin_key()
    {
        var r = await _app.CreateClient().PostAsJsonAsync("/admin/allowed-emails", new AllowEmailRequest("me@gmail.com", "Me"));
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
    }

    [Fact]
    public async Task Google_sign_in_is_off_without_a_client_id()
    {
        var real = new GoogleIdentity(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        Assert.Null(await real.ValidateAsync("anything", CancellationToken.None));
    }
}
