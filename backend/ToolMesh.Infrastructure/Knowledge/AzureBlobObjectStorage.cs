using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.Infrastructure.Knowledge;

public sealed class AzureBlobObjectStorage(BlobContainerClient containerClient) : IObjectStorage
{
    public async Task StoreAsync(
        string objectKey,
        Stream content,
        long contentLength,
        string contentType,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (contentLength < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(contentLength));
        }

        try
        {
            await containerClient.GetBlobClient(objectKey).UploadAsync(
                content,
                new BlobUploadOptions
                {
                    HttpHeaders = new BlobHttpHeaders { ContentType = contentType },
                },
                cancellationToken).ConfigureAwait(false);
        }
        catch (RequestFailedException exception)
        {
            throw new IOException("The document could not be stored in private object storage.", exception);
        }
    }

    public async Task<Stream> OpenReadAsync(
        string objectKey,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await containerClient.GetBlobClient(objectKey)
                .OpenReadAsync(cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        catch (RequestFailedException exception)
        {
            throw new IOException("The document could not be read from private object storage.", exception);
        }
    }

    public async Task DeleteAsync(string objectKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await containerClient.GetBlobClient(objectKey)
                .DeleteIfExistsAsync(cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        catch (RequestFailedException exception)
        {
            throw new IOException("The document could not be deleted from private object storage.", exception);
        }
    }
}
