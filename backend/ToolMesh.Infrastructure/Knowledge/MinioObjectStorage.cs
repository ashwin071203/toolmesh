using Minio;
using Minio.DataModel.Args;
using Minio.Exceptions;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.Infrastructure.Knowledge;

public sealed class MinioObjectStorage(
    IMinioClient client,
    string bucketName) : IObjectStorage
{
    public async Task StoreAsync(
        string objectKey,
        Stream content,
        long contentLength,
        string contentType,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (!await client.BucketExistsAsync(
                    new BucketExistsArgs().WithBucket(bucketName),
                    cancellationToken)
                .ConfigureAwait(false))
            {
                await client.MakeBucketAsync(
                    new MakeBucketArgs().WithBucket(bucketName),
                    cancellationToken)
                    .ConfigureAwait(false);
            }

            await client.PutObjectAsync(
                    new PutObjectArgs()
                        .WithBucket(bucketName)
                        .WithObject(objectKey)
                        .WithStreamData(content)
                        .WithObjectSize(contentLength)
                        .WithContentType(contentType),
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (MinioException exception)
        {
            throw new IOException("The document could not be stored in private object storage.", exception);
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    public async Task<Stream> OpenReadAsync(
        string objectKey,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var buffer = new MemoryStream();
        try
        {
            await client.GetObjectAsync(
                    new GetObjectArgs()
                        .WithBucket(bucketName)
                        .WithObject(objectKey)
                        .WithCallbackStream(stream => stream.CopyTo(buffer)),
                    cancellationToken)
                .ConfigureAwait(false);
            buffer.Position = 0;
            return buffer;
        }
        catch (MinioException exception)
        {
            await buffer.DisposeAsync().ConfigureAwait(false);
            throw new IOException("The document could not be read from private object storage.", exception);
        }
    }

    public async Task DeleteAsync(string objectKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await client.RemoveObjectAsync(
                    new RemoveObjectArgs()
                        .WithBucket(bucketName)
                        .WithObject(objectKey),
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (MinioException exception)
        {
            throw new IOException("The document could not be deleted from private object storage.", exception);
        }
    }
}
