using Azure.Monitor.OpenTelemetry.Exporter;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using ToolMesh.Application.Telemetry;

namespace ToolMesh.Infrastructure.Telemetry;

public static class TelemetryServiceCollectionExtensions
{
    public static IServiceCollection AddToolMeshTelemetry(
        this IServiceCollection services,
        IConfiguration configuration,
        string serviceName)
    {
        var otlpEndpointValue = configuration["Telemetry:Otlp:Endpoint"] ??
            configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];
        Uri? otlpEndpoint = null;
        if (!string.IsNullOrWhiteSpace(otlpEndpointValue) &&
            (!Uri.TryCreate(otlpEndpointValue, UriKind.Absolute, out otlpEndpoint) ||
             otlpEndpoint.Scheme is not ("http" or "https")))
        {
            throw new InvalidOperationException(
                "Telemetry:Otlp:Endpoint must be an absolute HTTP or HTTPS URL.");
        }

        var serviceVersion = typeof(TelemetryServiceCollectionExtensions).Assembly
            .GetName()
            .Version?
            .ToString() ?? "unknown";
        var telemetry = services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName, serviceVersion: serviceVersion))
            .WithMetrics(metrics => metrics
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter(ToolMeshTelemetry.InstrumentationName))
            .WithTracing(tracing => tracing
                .AddHttpClientInstrumentation()
                .AddProcessor(new QueryStringRedactingActivityProcessor()));

        if (otlpEndpoint is not null)
        {
            telemetry.WithMetrics(metrics => metrics.AddOtlpExporter(exporter =>
                exporter.Endpoint = otlpEndpoint));
            telemetry.WithTracing(tracing => tracing.AddOtlpExporter(exporter =>
                exporter.Endpoint = otlpEndpoint));
        }

        var azureMonitorConnectionString = configuration["Telemetry:AzureMonitor:ConnectionString"] ??
            configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"];
        if (!string.IsNullOrWhiteSpace(azureMonitorConnectionString))
        {
            telemetry.WithMetrics(metrics => metrics.AddAzureMonitorMetricExporter(exporter =>
                exporter.ConnectionString = azureMonitorConnectionString));
            telemetry.WithTracing(tracing => tracing.AddAzureMonitorTraceExporter(exporter =>
                exporter.ConnectionString = azureMonitorConnectionString));
        }

        return services;
    }
}
