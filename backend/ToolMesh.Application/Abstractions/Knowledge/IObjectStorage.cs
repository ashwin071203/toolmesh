namespace ToolMesh.Application.Interfaces;

public interface IObjectStorage
{
    Task StoreAsync(
        string objectKey,
        Stream content,
        long contentLength,
        string contentType,
        CancellationToken cancellationToken);

    Task<Stream> OpenReadAsync(
        string objectKey,
        CancellationToken cancellationToken);

    Task DeleteAsync(
        string objectKey,
        CancellationToken cancellationToken);
}
