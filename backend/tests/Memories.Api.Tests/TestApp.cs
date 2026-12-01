using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Memories.Api.Auth;
using Memories.Api.Endpoints;
using Memories.Api.Identity;
using Memories.Api.Storage;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Memories.Api.Tests;

/// <summary>Records what the API asks of Blob Storage instead of talking to Azure.</summary>
public sealed class FakePhotoStore : IPhotoStore
{
    public List<string> Containers { get; } = [];
    public List<string> Deleted { get; } = [];
    public List<(string Container, string Blob, string Kind)> Links { get; } = [];

    public Task CreateContainerAsync(string container, CancellationToken ct)
    {
        Containers.Add(container);
        return Task.CompletedTask;
    }

    public Task DeleteContainerAsync(string container, CancellationToken ct)
    {
        Deleted.Add(container);
        return Task.CompletedTask;
    }

    public Task<Uri> UploadLinkAsync(string container, string blobName, TimeSpan lifetime, CancellationToken ct)
    {
        Links.Add((container, blobName, "write"));
        return Task.FromResult(new Uri($"https://store.test/{container}/{blobName}?sig=write"));
    }

    public Task<Uri> DownloadLinkAsync(string container, string blobName, TimeSpan lifetime, CancellationToken ct)
    {
        Links.Add((container, blobName, "read"));
        return Task.FromResult(new Uri($"https://store.test/{container}/{blobName}?sig=read"));
    }
}

/// <summary>Stands in for Google: a token is just a key into this table.</summary>
public sealed class FakeGoogle : IGoogleIdentity
{
    public Dictionary<string, GoogleAccount> Tokens { get; } = [];

    public Task<GoogleAccount?> ValidateAsync(string idToken, CancellationToken ct) =>
        Task.FromResult(Tokens.TryGetValue(idToken, out var a) ? a : null);
}

/// <summary>The real API with a throw-away SQLite file, the fake store and fake Google.</summary>
public sealed class TestApp : WebApplicationFactory<Program>
{
    public const string AdminKey = "test-admin-key-0123456789abcdef0123456789";
    private readonly string _dbFile = Path.Combine(Path.GetTempPath(), $"memories-test-{Guid.NewGuid():N}.db");

    public FakePhotoStore Store { get; } = new();
    public FakeGoogle Google { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Database:Provider", "Sqlite");
        builder.UseSetting("ConnectionStrings:Memories", $"Data Source={_dbFile}");
        builder.UseSetting("Admin:Key", AdminKey);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IPhotoStore>(Store);
            services.AddSingleton<IGoogleIdentity>(Google);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { File.Delete(_dbFile); } catch (IOException) { }
    }

    public HttpClient Admin()
    {
        var c = CreateClient();
        c.DefaultRequestHeaders.Add(AdminKeyFilter.Header, AdminKey);
        return c;
    }

    public async Task<NewUserResponse> AddUserAsync(string name)
    {
        var r = await Admin().PostAsJsonAsync("/admin/users", new NewUserRequest(name));
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<NewUserResponse>())!;
    }

    public async Task AllowAsync(string email, string name)
    {
        var r = await Admin().PostAsJsonAsync("/admin/allowed-emails", new AllowEmailRequest(email, name));
        r.EnsureSuccessStatusCode();
    }

    /// <summary>Signs in with Google on a new phone. Returns the response and the phone (paired if it worked).</summary>
    public async Task<(HttpResponseMessage Response, Phone Phone)> PairWithGoogleAsync(string token, string name = "Pixel")
    {
        var phone = new Phone(this);
        var r = await CreateClient().PostAsJsonAsync("/pair/google", new GooglePairRequest(token, name, phone.PublicKey));
        if (r.IsSuccessStatusCode)
        {
            phone.DeviceId = (await r.Content.ReadFromJsonAsync<PairResponse>())!.DeviceId;
        }
        return (r, phone);
    }

    public async Task<Phone> PairAsync(string setupCode, string name = "Pixel")
    {
        var phone = new Phone(this);
        var r = await CreateClient().PostAsJsonAsync("/pair", new PairRequest(setupCode, name, phone.PublicKey));
        r.EnsureSuccessStatusCode();
        phone.DeviceId = (await r.Content.ReadFromJsonAsync<PairResponse>())!.DeviceId;
        return phone;
    }
}

/// <summary>A pretend phone: holds a P-256 key like the Android Keystore and signs requests the same way.</summary>
public sealed class Phone(TestApp app)
{
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public string PublicKey => Convert.ToBase64String(_key.ExportSubjectPublicKeyInfo());
    public Guid DeviceId { get; set; }

    /// <summary>Signs text with this phone's key, the way the Android Keystore does (DER).</summary>
    public byte[] Sign(string text) =>
        _key.SignData(Encoding.UTF8.GetBytes(text), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

    /// <summary>Clock offset, to test stale timestamps.</summary>
    public TimeSpan ClockOffset { get; set; }

    public Task<HttpResponseMessage> GetAsync(string path) => SendAsync(HttpMethod.Get, path, null);
    public Task<HttpResponseMessage> PostAsync(string path, object? body) => SendAsync(HttpMethod.Post, path, body);
    public Task<HttpResponseMessage> DeleteAsync(string path) => SendAsync(HttpMethod.Delete, path, null);

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, ECDsa? signWith = null)
    {
        var bytes = body is null ? Array.Empty<byte>() : await JsonContent.Create(body).ReadAsByteArrayAsync();
        var timestamp = DateTimeOffset.UtcNow.Add(ClockOffset).ToUnixTimeSeconds().ToString();
        var toSign = DeviceSignature.StringToSign(method.Method, path, timestamp, bytes);
        var signature = (signWith ?? _key).SignData(Encoding.UTF8.GetBytes(toSign), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);

        var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = new ByteArrayContent(bytes);
            request.Content.Headers.ContentType = new("application/json");
        }
        request.Headers.Add(DeviceSignature.DeviceHeader, DeviceId.ToString());
        request.Headers.Add(DeviceSignature.TimestampHeader, timestamp);
        request.Headers.Add(DeviceSignature.SignatureHeader, Convert.ToBase64String(signature));
        return await app.CreateClient().SendAsync(request);
    }
}
