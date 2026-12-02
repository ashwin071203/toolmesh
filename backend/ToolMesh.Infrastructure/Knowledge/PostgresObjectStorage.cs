using Npgsql;
using NpgsqlTypes;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.Infrastructure.Knowledge;

/// <summary>
/// Stores private document objects in a PostgreSQL table. Intended for single-service demo
/// deployments that have no object store; MinIO/S3 or Azure Blob remain the production options.
/// </summary>
public sealed class PostgresObjectStorage(NpgsqlDataSource dataSource) : IObjectStorage
{
    private const string EnsureTableSql = """
        CREATE TABLE IF NOT EXISTS "ObjectStorageEntries" (
            "ObjectKey" text PRIMARY KEY,
            "Content" bytea NOT NULL,
            "ContentType" text NOT NULL,
            "CreatedAtUtc" timestamptz NOT NULL DEFAULT now()
        )
        """;

    private static readonly SemaphoreSlim TableLock = new(1, 1);
    private static volatile bool _tableReady;

    public async Task StoreAsync(
        string objectKey,
        Stream content,
        long contentLength,
        string contentType,
        CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream(contentLength is > 0 and <= int.MaxValue ? (int)contentLength : 0);
        await content.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
        if (buffer.Length != contentLength)
        {
            throw new IOException("The document length did not match the declared content length.");
        }

        await ExecuteAsync(
            """
            INSERT INTO "ObjectStorageEntries" ("ObjectKey", "Content", "ContentType")
            VALUES (@key, @content, @contentType)
            ON CONFLICT ("ObjectKey") DO UPDATE
            SET "Content" = EXCLUDED."Content", "ContentType" = EXCLUDED."ContentType", "CreatedAtUtc" = now()
            """,
            command =>
            {
                command.Parameters.AddWithValue("key", objectKey);
                command.Parameters.Add(new NpgsqlParameter("content", NpgsqlDbType.Bytea) { Value = buffer.ToArray() });
                command.Parameters.AddWithValue("contentType", contentType);
            },
            "The document could not be stored in private object storage.",
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<Stream> OpenReadAsync(string objectKey, CancellationToken cancellationToken)
    {
        await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var command = dataSource.CreateCommand(
                """SELECT "Content" FROM "ObjectStorageEntries" WHERE "ObjectKey" = @key""");
            command.Parameters.AddWithValue("key", objectKey);
            var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return value is byte[] bytes
                ? new MemoryStream(bytes, writable: false)
                : throw new IOException("The document could not be found in private object storage.");
        }
        catch (NpgsqlException exception)
        {
            throw new IOException("The document could not be read from private object storage.", exception);
        }
    }

    public Task DeleteAsync(string objectKey, CancellationToken cancellationToken) =>
        ExecuteAsync(
            """DELETE FROM "ObjectStorageEntries" WHERE "ObjectKey" = @key""",
            command => command.Parameters.AddWithValue("key", objectKey),
            "The document could not be deleted from private object storage.",
            cancellationToken);

    private async Task ExecuteAsync(
        string sql,
        Action<NpgsqlCommand> bind,
        string failureMessage,
        CancellationToken cancellationToken)
    {
        await EnsureTableAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var command = dataSource.CreateCommand(sql);
            bind(command);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (NpgsqlException exception)
        {
            throw new IOException(failureMessage, exception);
        }
    }

    private async Task EnsureTableAsync(CancellationToken cancellationToken)
    {
        if (_tableReady)
        {
            return;
        }

        await TableLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_tableReady)
            {
                await using var command = dataSource.CreateCommand(EnsureTableSql);
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                _tableReady = true;
            }
        }
        catch (NpgsqlException exception)
        {
            throw new IOException("Private object storage could not be initialised.", exception);
        }
        finally
        {
            TableLock.Release();
        }
    }
}
