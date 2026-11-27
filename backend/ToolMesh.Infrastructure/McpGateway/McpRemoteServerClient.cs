using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;

namespace ToolMesh.Infrastructure.McpGateway;

public sealed class McpRemoteServerClient(IHostEnvironment hostEnvironment) : IMcpRemoteServerClient
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    public Task<IReadOnlyList<McpRemoteToolDefinition>> DiscoverToolsAsync(
        string baseUrl,
        string transportType,
        string? bearerToken,
        CancellationToken cancellationToken) =>
        WithClientAsync(baseUrl, transportType, bearerToken, async client =>
        {
            var tools = await client.ListToolsAsync(cancellationToken: cancellationToken);
            return (IReadOnlyList<McpRemoteToolDefinition>)tools.Select(tool =>
                new McpRemoteToolDefinition(
                    tool.Name,
                    tool.Description ?? string.Empty,
                    tool.ProtocolTool.InputSchema.GetRawText(),
                    tool.ProtocolTool.OutputSchema?.GetRawText())).ToArray();
        }, cancellationToken);

    public Task<McpRemoteToolResult> InvokeToolAsync(
        string baseUrl,
        string transportType,
        string? bearerToken,
        string toolName,
        IReadOnlyDictionary<string, object?> arguments,
        CancellationToken cancellationToken) =>
        WithClientAsync(baseUrl, transportType, bearerToken, async client =>
        {
            var result = await client.CallToolAsync(
                toolName,
                arguments,
                cancellationToken: cancellationToken);
            var content = result.StructuredContent?.GetRawText()
                ?? JsonSerializer.Serialize(result.Content);
            return new McpRemoteToolResult(content, result.IsError == true);
        }, cancellationToken);

    private async Task<TResult> WithClientAsync<TResult>(
        string baseUrl,
        string transportType,
        string? bearerToken,
        Func<McpClient, Task<TResult>> action,
        CancellationToken cancellationToken)
    {
        try
        {
            var endpoint = new Uri(baseUrl, UriKind.Absolute);
            var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                UseProxy = false,
                ConnectCallback = ConnectToPublicAddressAsync,
            };
            using var httpClient = new HttpClient(handler)
            {
                Timeout = RequestTimeout,
            };

            var headers = string.IsNullOrWhiteSpace(bearerToken)
                ? null
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Authorization"] = $"Bearer {bearerToken}",
                };
            await using var transport = new HttpClientTransport(
                new HttpClientTransportOptions
                {
                    Endpoint = endpoint,
                    Name = $"ToolMesh {endpoint.Host}",
                    TransportMode = string.Equals(transportType, "sse", StringComparison.OrdinalIgnoreCase)
                        ? HttpTransportMode.Sse
                        : HttpTransportMode.StreamableHttp,
                    EnableStandaloneGetStream = false,
                    AdditionalHeaders = headers,
                },
                httpClient);
            await using var client = await McpClient.CreateAsync(
                transport,
                cancellationToken: cancellationToken);

            return await action(client);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is HttpRequestException or
                IOException or
                TimeoutException or
                InvalidOperationException or
                ArgumentException or
                SocketException or
                McpException)
        {
            throw new McpRemoteServerException(
                "The configured MCP server request failed.",
                exception);
        }
    }

    private async ValueTask<Stream> ConnectToPublicAddressAsync(
        SocketsHttpConnectionContext context,
        CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        var isLoopbackDevelopmentHost = hostEnvironment.IsDevelopment() &&
            (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) ||
             IPAddress.TryParse(host, out var parsedHostAddress) && IPAddress.IsLoopback(parsedHostAddress));
        IPAddress[] addresses;
        if (IPAddress.TryParse(host, out var literal))
        {
            addresses = [literal];
        }
        else
        {
            addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
        }

        if (addresses.Length == 0 ||
            addresses.Any(address => !IsAllowedAddress(address, isLoopbackDevelopmentHost)))
        {
            throw new HttpRequestException("The MCP server resolved to a restricted network address.");
        }

        Exception? lastError = null;
        foreach (var address in addresses)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(address, context.DnsEndPoint.Port, cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException exception)
            {
                socket.Dispose();
                lastError = exception;
            }
        }

        throw new HttpRequestException("The MCP server could not be reached.", lastError);
    }

    private static bool IsAllowedAddress(IPAddress address, bool allowLoopbackDevelopment)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return allowLoopbackDevelopment;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            return bytes[0] != 0 &&
                bytes[0] != 10 &&
                bytes[0] < 127 &&
                !(bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127) &&
                !(bytes[0] == 169 && bytes[1] == 254) &&
                !(bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) &&
                !(bytes[0] == 192 && bytes[1] == 168) &&
                !(bytes[0] == 192 && bytes[1] == 0) &&
                !(bytes[0] == 198 && (bytes[1] == 18 || bytes[1] == 19 || bytes[1] == 51)) &&
                !(bytes[0] == 203 && bytes[1] == 0) &&
                bytes[0] < 224;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var bytes = address.GetAddressBytes();
            return (bytes[0] & 0xe0) == 0x20 &&
                !address.IsIPv6LinkLocal &&
                !address.IsIPv6SiteLocal &&
                bytes[0] != 0xfc &&
                bytes[0] != 0xfd &&
                bytes[0] != 0xff &&
                !(bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0d && bytes[3] == 0xb8);
        }

        return false;
    }
}
