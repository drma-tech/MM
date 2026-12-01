using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;
using Microsoft.Extensions.Configuration;
using static MM.Common.Core.Helper.ImageHelper;

namespace MM.API.Core;

public class StorageHelper(IConfiguration configuration)
{
    private const string BlobConnectionString = "Azure:BlobConnectionString";

    public IConfiguration Configuration { get; } = configuration;

    public async Task UploadPhoto(PhotoType type, Stream stream, string fileName, CancellationToken cancellationToken)
    {
        var container = new BlobContainerClient(Configuration.GetValue<string>(BlobConnectionString), GetPhotoContainer(type));
        var client = container.GetBlobClient(fileName);

        var headers = new BlobHttpHeaders { ContentType = "image/jpeg" };

        await client.UploadAsync(stream, headers, cancellationToken: cancellationToken);
    }

    public string GeneratePhotoToken(PhotoType type, string? photoId, DateTimeOffset expiration)
    {
        if (photoId.Empty()) throw new ArgumentException("Photo ID is required.", nameof(photoId));

        var container = new BlobContainerClient(Configuration.GetValue<string>(BlobConnectionString), GetPhotoContainer(type));
        var blob = container.GetBlobClient(photoId);

        var sasBuilder = new BlobSasBuilder
        {
            BlobContainerName = container.Name,
            BlobName = photoId,
            Resource = "b",
            ExpiresOn = expiration,
            Protocol = SasProtocol.Https,
        };

        sasBuilder.SetPermissions(BlobSasPermissions.Read);

        return blob.GenerateSasUri(sasBuilder).Query;
    }

    public async Task DeletePhoto(PhotoType type, string? pictureId, CancellationToken cancellationToken)
    {
        if (pictureId.Empty()) throw new ArgumentNullException(nameof(pictureId));

        var container = new BlobContainerClient(Configuration.GetValue<string>(BlobConnectionString), GetPhotoContainer(type));
        var blob = container.GetBlobClient(pictureId);

        if (await blob.ExistsAsync(cancellationToken))
            await blob.DeleteAsync(DeleteSnapshotsOption.IncludeSnapshots, cancellationToken: cancellationToken);
    }

    public async Task<Stream?> GetSafetyPhoto(SafetyType type, string? fileName, CancellationToken cancellationToken)
    {
        if (fileName.Empty()) return null;

        var container = new BlobContainerClient(Configuration.GetValue<string>(BlobConnectionString), GetSafetyContainer(type));
        var client = container.GetBlobClient(fileName);

        if (!await client.ExistsAsync(cancellationToken))
            throw new FileNotFoundException(fileName);

        var response = await client.DownloadStreamingAsync(cancellationToken: cancellationToken);

        return response.Value.Content;
    }

    public async Task UploadSafetyPhoto(SafetyType type, Stream stream, string fileName, string userId, CancellationToken cancellationToken)
    {
        var container = new BlobContainerClient(Configuration.GetValue<string>(BlobConnectionString), GetSafetyContainer(type));
        var client = container.GetBlobClient(fileName);

        var headers = new BlobHttpHeaders { ContentType = "image/jpeg" };

        await client.UploadAsync(stream, headers, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "id", userId } }, cancellationToken: cancellationToken);
    }

    public async Task DeleteSafetyPhoto(SafetyType type, string? pictureId, CancellationToken cancellationToken)
    {
        if (pictureId.Empty()) throw new ArgumentNullException(nameof(pictureId));

        var container = new BlobContainerClient(Configuration.GetValue<string>(BlobConnectionString), GetSafetyContainer(type));
        var blob = container.GetBlobClient(pictureId);

        if (await blob.ExistsAsync(cancellationToken))
            await blob.DeleteAsync(DeleteSnapshotsOption.IncludeSnapshots, cancellationToken: cancellationToken);
    }
}