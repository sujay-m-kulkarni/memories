namespace Memories.Api.Storage;

/// <summary>Blob Storage, one container per user. Links it hands out reach a single file in a single container.</summary>
public interface IPhotoStore
{
    Task CreateContainerAsync(string container, CancellationToken ct);

    Task DeleteContainerAsync(string container, CancellationToken ct);

    /// <summary>A short-lived link that can only create or write this one file.</summary>
    Task<Uri> UploadLinkAsync(string container, string blobName, TimeSpan lifetime, CancellationToken ct);

    /// <summary>A short-lived link that can only read this one file.</summary>
    Task<Uri> DownloadLinkAsync(string container, string blobName, TimeSpan lifetime, CancellationToken ct);
}
