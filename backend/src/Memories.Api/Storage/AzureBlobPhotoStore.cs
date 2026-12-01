using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;

namespace Memories.Api.Storage;

/// <summary>
/// Azure Blob Storage. In Azure it signs in with the app's managed identity and hands out
/// user-delegation SAS links (no storage account key anywhere). For local runs against Azurite,
/// set Storage:ConnectionString and it signs links with the account key instead.
/// </summary>
public sealed class AzureBlobPhotoStore : IPhotoStore
{
    private readonly BlobServiceClient _service;
    private readonly bool _canSignWithKey;
    private readonly SemaphoreSlim _keyLock = new(1, 1);
    private UserDelegationKey? _delegationKey;

    public AzureBlobPhotoStore(IConfiguration config)
    {
        var connection = config["Storage:ConnectionString"];
        if (!string.IsNullOrWhiteSpace(connection))
        {
            _service = new BlobServiceClient(connection);
            _canSignWithKey = true;
        }
        else
        {
            var accountUrl = config["Storage:AccountUrl"]
                ?? throw new InvalidOperationException("Set Storage:AccountUrl (or Storage:ConnectionString for local runs).");
            _service = new BlobServiceClient(new Uri(accountUrl), new DefaultAzureCredential());
        }
    }

    public async Task CreateContainerAsync(string container, CancellationToken ct) =>
        await _service.GetBlobContainerClient(container).CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: ct);

    public async Task DeleteContainerAsync(string container, CancellationToken ct) =>
        await _service.GetBlobContainerClient(container).DeleteIfExistsAsync(cancellationToken: ct);

    public Task<Uri> UploadLinkAsync(string container, string blobName, TimeSpan lifetime, CancellationToken ct) =>
        LinkAsync(container, blobName, lifetime, BlobSasPermissions.Create | BlobSasPermissions.Write, ct);

    public Task<Uri> DownloadLinkAsync(string container, string blobName, TimeSpan lifetime, CancellationToken ct) =>
        LinkAsync(container, blobName, lifetime, BlobSasPermissions.Read, ct);

    private async Task<Uri> LinkAsync(string container, string blobName, TimeSpan lifetime, BlobSasPermissions permissions, CancellationToken ct)
    {
        var blob = _service.GetBlobContainerClient(container).GetBlobClient(blobName);
        var now = DateTimeOffset.UtcNow;
        var sas = new BlobSasBuilder
        {
            BlobContainerName = container,
            BlobName = blobName,
            Resource = "b",
            StartsOn = now.AddMinutes(-5), // allow for clock differences
            ExpiresOn = now.Add(lifetime),
            Protocol = SasProtocol.Https,
        };
        sas.SetPermissions(permissions);

        if (_canSignWithKey)
        {
            return blob.GenerateSasUri(sas);
        }

        var key = await DelegationKeyAsync(ct);
        var query = sas.ToSasQueryParameters(key, _service.AccountName).ToString();
        return new UriBuilder(blob.Uri) { Query = query }.Uri;
    }

    // A user delegation key is valid for up to 7 days; ask for one day and renew an hour before it ends.
    private async Task<UserDelegationKey> DelegationKeyAsync(CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        if (_delegationKey is { } k && k.SignedExpiresOn > now.AddHours(1))
        {
            return k;
        }
        await _keyLock.WaitAsync(ct);
        try
        {
            if (_delegationKey is { } again && again.SignedExpiresOn > now.AddHours(1))
            {
                return again;
            }
#pragma warning disable CS0618 // newer SDKs add an options overload; this one stays supported
            var response = await _service.GetUserDelegationKeyAsync(now.AddMinutes(-5), now.AddDays(1), ct);
#pragma warning restore CS0618
            _delegationKey = response.Value;
            return _delegationKey;
        }
        finally
        {
            _keyLock.Release();
        }
    }
}
