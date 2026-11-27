using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Minio;
using Pgvector.EntityFrameworkCore;
using StackExchange.Redis;
using ToolMesh.Application;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain.Enums;
using ToolMesh.Infrastructure.Integrations;
using ToolMesh.Infrastructure.Agents;
using ToolMesh.Infrastructure.Approvals;
using ToolMesh.Infrastructure.Knowledge;
using ToolMesh.Infrastructure.McpGateway;
using ToolMesh.Infrastructure.Persistence;

namespace ToolMesh.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var postgresConnectionString = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("ConnectionStrings:Postgres is required.");
        var redisConnectionString = configuration["Redis:ConnectionString"]
            ?? throw new InvalidOperationException("Redis:ConnectionString is required.");

        services.AddOptions<JwtOptions>()
            .BindConfiguration("Jwt");
        services.AddSingleton<JwtOptions>(provider =>
            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<JwtOptions>>().Value);
        var authFlowOptions = new AuthFlowOptions();
        configuration.GetSection("Auth").Bind(authFlowOptions);
        services.AddSingleton(authFlowOptions);
        services.AddScoped<IEmailSender, SmtpEmailSender>();
        var retrievalOptions = new KnowledgeRetrievalOptions();
        configuration.GetSection("Knowledge:Retrieval").Bind(retrievalOptions);
        if (retrievalOptions.CandidateMultiplier is < 1 or > 8 ||
            retrievalOptions.ReciprocalRankConstant is < 1 or > 500 ||
            retrievalOptions.KeywordWeight is <= 0 or > 10 ||
            retrievalOptions.SemanticWeight is <= 0 or > 10 ||
            retrievalOptions.MinimumResultsBeforeRefinement is < 1 or > 8 ||
            retrievalOptions.MaximumRefinementQueries is < 0 or > 2)
        {
            throw new InvalidOperationException(
                "Knowledge retrieval options must use bounded candidate, rank, and weight values.");
        }

        var rerankerEndpoint = configuration["Knowledge:Reranking:Endpoint"]
            ?? "http://localhost:8082/";
        if (!Uri.TryCreate(rerankerEndpoint, UriKind.Absolute, out var rerankerUri) ||
            rerankerUri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException(
                "Knowledge:Reranking:Endpoint must be an absolute HTTP or HTTPS URL.");
        }

        services.AddSingleton(retrievalOptions);

        var embeddingOptions = new KnowledgeEmbeddingOptions();
        configuration.GetSection("Knowledge:Embeddings").Bind(embeddingOptions);
        if (string.IsNullOrWhiteSpace(embeddingOptions.ModelId) ||
            embeddingOptions.ModelId.Length > 200 ||
            embeddingOptions.Dimensions is < 1 or > 2000)
        {
            throw new InvalidOperationException(
                "Knowledge embedding model and dimensions must be configured with a supported vector size from 1 to 2000.");
        }

        services.AddSingleton(embeddingOptions);

        services.AddDbContext<ToolMeshDbContext>(options =>
            options.UseNpgsql(postgresConnectionString, postgres => postgres.UseVector()));

        services.AddScoped<IUserRepository, EfUserRepository>();
        services.AddScoped<IRefreshTokenRepository, EfRefreshTokenRepository>();
        services.AddScoped<EfWorkspaceRepository>();
        services.AddScoped<IWorkspaceRepository>(provider =>
            provider.GetRequiredService<EfWorkspaceRepository>());
        services.AddScoped<IWorkspaceOwnershipRepository>(provider =>
            provider.GetRequiredService<EfWorkspaceRepository>());
        services.AddScoped<IAgentProfileRepository, EfAgentProfileRepository>();
        services.AddScoped<IAgentConversationRepository, EfAgentConversationRepository>();
        services.AddScoped<IApprovalRepository, EfApprovalRepository>();
        services.AddScoped<IAuditRepository, EfAuditRepository>();
        services.AddScoped<IAuditRetentionRepository, EfAuditRepository>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IAgentToolExecutor, AgentMcpToolExecutor>();
        services.AddScoped<IIntegrationRepository, EfIntegrationRepository>();
        services.AddScoped<IIntegrationRefreshLock, RedisIntegrationRefreshLock>();
        services.AddScoped<IMcpGatewayRepository, EfMcpGatewayRepository>();
        services.AddScoped<IKnowledgeRepository, EfKnowledgeRepository>();
        services.AddScoped<IKnowledgeAnswerTraceRepository, EfKnowledgeAnswerTraceRepository>();
        services.AddScoped<IKnowledgeRagEvaluationRepository, EfKnowledgeRagEvaluationRepository>();
        services.AddScoped<KnowledgeService>();
        services.AddScoped<IKnowledgeService>(provider => provider.GetRequiredService<KnowledgeService>());
        services.AddScoped<IKnowledgeAnswerService, KnowledgeAnswerService>();
        services.AddScoped<IKnowledgeRagEvaluationService, KnowledgeRagEvaluationService>();
        services.AddScoped<IKnowledgeSourceDocumentService>(provider =>
            provider.GetRequiredService<KnowledgeService>());
        services.AddScoped<IKnowledgeSourceService, KnowledgeSourceService>();
        services.AddScoped<IKnowledgeIngestionService, KnowledgeIngestionService>();
        services.AddScoped<IDocumentTextExtractor, DocumentTextExtractor>();
        var objectStorageProvider = configuration["Storage:Provider"] ?? "Minio";
        if (string.Equals(objectStorageProvider, "AzureBlob", StringComparison.OrdinalIgnoreCase))
        {
            var blobEndpoint = configuration["Storage:AzureBlob:Endpoint"];
            var containerName = configuration["Storage:AzureBlob:Container"];
            if (!Uri.TryCreate(blobEndpoint, UriKind.Absolute, out var blobUri) ||
                blobUri.Scheme != Uri.UriSchemeHttps ||
                blobUri.UserInfo.Length > 0 ||
                blobUri.Query.Length > 0 ||
                blobUri.Fragment.Length > 0 ||
                string.IsNullOrWhiteSpace(containerName))
            {
                throw new InvalidOperationException(
                    "Azure Blob storage requires an HTTPS Storage:AzureBlob:Endpoint and a Storage:AzureBlob:Container.");
            }

            var blobContainerUri = new Uri(blobUri, Uri.EscapeDataString(containerName));
            services.AddSingleton<BlobContainerClient>(_ => new BlobContainerClient(
                blobContainerUri,
                new ManagedIdentityCredential(ManagedIdentityId.SystemAssigned),
                new BlobClientOptions()));
            services.AddScoped<IObjectStorage, AzureBlobObjectStorage>();
        }
        else if (string.Equals(objectStorageProvider, "Minio", StringComparison.OrdinalIgnoreCase))
        {
            var (minioHost, minioUseSsl) = ParseMinioEndpoint(
                configuration["Storage:Minio:Endpoint"] ?? "http://localhost:9000");
            services.AddSingleton<IMinioClient>(_ => new MinioClient()
                .WithEndpoint(minioHost)
                .WithSSL(minioUseSsl)
                .WithCredentials(
                    configuration["Storage:Minio:AccessKey"] ?? "toolmesh-local",
                    configuration["Storage:Minio:SecretKey"] ?? "toolmesh-local-password")
                .Build());
            services.AddScoped<IObjectStorage>(serviceProvider =>
                new MinioObjectStorage(
                    serviceProvider.GetRequiredService<IMinioClient>(),
                    configuration["Storage:Minio:Bucket"] ?? "toolmesh-documents"));
        }
        else
        {
            throw new InvalidOperationException(
                "Storage:Provider must be either Minio or AzureBlob.");
        }

        services.AddScoped<IAuthenticationService, AuthenticationService>();
        services.AddScoped<IWorkspaceService, WorkspaceService>();
        services.AddScoped<IAgentProfileService, AgentProfileService>();
        services.AddScoped<IAgentConversationService, AgentConversationService>();
        services.AddScoped<IAgentExecutionRecoveryService, AgentExecutionRecoveryService>();
        services.AddScoped<IApprovalService, ApprovalService>();
        services.AddScoped<IAgentExecutionEngine, SemanticKernelAgentExecutionEngine>();
        services.AddScoped<IIntegrationService, IntegrationService>();
        services.AddScoped<IIntegrationOAuthService, IntegrationOAuthService>();
        // Registered here (not in the API host) so every host that resolves
        // McpGatewayService, including the background worker, can construct it.
        services.AddScoped<IMcpRemoteServerClient, McpRemoteServerClient>();
        services.AddScoped<McpGatewayService>();
        services.AddScoped<IMcpGatewayService>(provider =>
            provider.GetRequiredService<McpGatewayService>());
        services.AddScoped<IApprovedToolExecutor>(provider =>
            provider.GetRequiredService<McpGatewayService>());
        services.AddScoped<IPasswordHasher, BcryptPasswordHasher>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddSingleton<IIntegrationCredentialProtector, AesIntegrationCredentialProtector>();
        services.AddHttpClient<ITextEmbeddingGenerator, SentenceTransformerEmbeddingGenerator>(client =>
        {
            var endpoint = configuration["Knowledge:Embeddings:Endpoint"] ?? "http://localhost:8081/";
            client.BaseAddress = new Uri(endpoint);
            client.Timeout = TimeSpan.FromMinutes(2);
        });
        services.AddHttpClient<IKnowledgeAnswerGenerator, OllamaKnowledgeAnswerGenerator>(client =>
        {
            var endpoint = configuration["Knowledge:Chat:Endpoint"] ?? "http://localhost:11434/";
            client.BaseAddress = new Uri(endpoint);
            client.Timeout = TimeSpan.FromMinutes(2);
        });
        services.AddHttpClient("AgentChat", client =>
        {
            client.Timeout = TimeSpan.FromMinutes(2);
        });
        services.AddHttpClient<IKnowledgeQueryPlanner, OllamaKnowledgeQueryPlanner>(client =>
        {
            var endpoint = configuration["Knowledge:Chat:Endpoint"] ?? "http://localhost:11434/";
            client.BaseAddress = new Uri(endpoint);
            client.Timeout = TimeSpan.FromMinutes(1);
        });
        services.AddHttpClient<IKnowledgeReranker, HuggingFaceTextReranker>(client =>
        {
            client.BaseAddress = rerankerUri;
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        services.AddHttpClient<GitHubIntegrationConnector>(client =>
        {
            client.BaseAddress = new Uri("https://api.github.com/");
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ToolMesh/1.0");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        });
        services.AddScoped<IIntegrationConnector>(
            serviceProvider => serviceProvider.GetRequiredService<GitHubIntegrationConnector>());
        services.AddHttpClient<GitHubKnowledgeSourceConnector>(client =>
        {
            client.BaseAddress = new Uri("https://api.github.com/");
            client.Timeout = TimeSpan.FromSeconds(60);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ToolMesh/1.0");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        });
        services.AddScoped<IKnowledgeSourceConnector>(
            serviceProvider => serviceProvider.GetRequiredService<GitHubKnowledgeSourceConnector>());
        services.AddHttpClient("GoogleApi", client =>
        {
            client.BaseAddress = new Uri("https://www.googleapis.com/");
            client.Timeout = TimeSpan.FromSeconds(60);
        });
        services.AddScoped<IKnowledgeSourceConnector, GmailKnowledgeSourceConnector>();
        services.AddScoped<IKnowledgeSourceConnector, GoogleDriveKnowledgeSourceConnector>();
        services.AddScoped<IIntegrationConnector>(serviceProvider =>
            new GoogleIntegrationConnector(
                serviceProvider.GetRequiredService<IHttpClientFactory>(),
                IntegrationProvider.Gmail));
        services.AddScoped<IIntegrationConnector>(serviceProvider =>
            new GoogleIntegrationConnector(
                serviceProvider.GetRequiredService<IHttpClientFactory>(),
                IntegrationProvider.GoogleDrive));
        services.AddHttpClient<SlackIntegrationConnector>(client =>
        {
            client.BaseAddress = new Uri("https://slack.com/");
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddScoped<IIntegrationConnector>(
            serviceProvider => serviceProvider.GetRequiredService<SlackIntegrationConnector>());
        services.AddHttpClient<SlackKnowledgeSourceConnector>(client =>
        {
            client.BaseAddress = new Uri("https://slack.com/");
            client.Timeout = TimeSpan.FromSeconds(60);
        });
        services.AddScoped<IKnowledgeSourceConnector>(
            serviceProvider => serviceProvider.GetRequiredService<SlackKnowledgeSourceConnector>());
        services.AddHttpClient<NotionIntegrationConnector>(client =>
        {
            client.BaseAddress = new Uri("https://api.notion.com/");
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddHttpClient<IKnowledgeSourceConnector, NotionKnowledgeSourceConnector>(client =>
        {
            client.BaseAddress = new Uri("https://api.notion.com/");
            client.Timeout = TimeSpan.FromSeconds(60);
        });
        services.AddScoped<IIntegrationConnector>(
            serviceProvider => serviceProvider.GetRequiredService<NotionIntegrationConnector>());

        services.AddHttpClient<GitHubOAuthTokenClient>(client =>
        {
            client.BaseAddress = new Uri("https://github.com/");
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddScoped<IIntegrationOAuthProvider>(
            serviceProvider => serviceProvider.GetRequiredService<GitHubOAuthTokenClient>());
        services.AddScoped<IIntegrationTokenRefresher>(
            serviceProvider => serviceProvider.GetRequiredService<GitHubOAuthTokenClient>());
        services.AddHttpClient<GoogleOAuthProvider>(client =>
        {
            client.BaseAddress = new Uri("https://oauth2.googleapis.com/");
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddScoped<IIntegrationOAuthProvider>(
            serviceProvider => serviceProvider.GetRequiredService<GoogleOAuthProvider>());
        services.AddScoped<IIntegrationTokenRefresher>(
            serviceProvider => serviceProvider.GetRequiredService<GoogleOAuthProvider>());
        services.AddHttpClient<SlackOAuthProvider>(client =>
        {
            client.BaseAddress = new Uri("https://slack.com/");
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddScoped<IIntegrationOAuthProvider>(
            serviceProvider => serviceProvider.GetRequiredService<SlackOAuthProvider>());
        services.AddScoped<IIntegrationTokenRefresher>(
            serviceProvider => serviceProvider.GetRequiredService<SlackOAuthProvider>());
        services.AddHttpClient<NotionOAuthProvider>(client =>
        {
            client.BaseAddress = new Uri("https://api.notion.com/");
            client.Timeout = TimeSpan.FromSeconds(30);
        });
        services.AddScoped<IIntegrationOAuthProvider>(
            serviceProvider => serviceProvider.GetRequiredService<NotionOAuthProvider>());
        services.AddScoped<IIntegrationTokenRefresher>(
            serviceProvider => serviceProvider.GetRequiredService<NotionOAuthProvider>());

        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var options = ConfigurationOptions.Parse(redisConnectionString);
            options.AbortOnConnectFail = false;
            options.ConnectRetry = 1;
            return ConnectionMultiplexer.Connect(options);
        });

        return services;
    }

    /// <summary>
    /// The MinIO SDK expects "host:port" and a separate SSL flag, while configuration
    /// conventionally uses a URL. Accept both forms; a URL's scheme selects SSL.
    /// </summary>
    internal static (string HostAndPort, bool UseSsl) ParseMinioEndpoint(string endpoint)
    {
        if (endpoint.Contains("://", StringComparison.Ordinal))
        {
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
                uri.Scheme is not ("http" or "https") ||
                uri.AbsolutePath is not ("" or "/"))
            {
                throw new InvalidOperationException(
                    "Storage:Minio:Endpoint must be host:port or an http(s) URL without a path.");
            }

            return (uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}", uri.Scheme == "https");
        }

        return (endpoint, false);
    }
}
