using Microsoft.EntityFrameworkCore;
using Pgvector.EntityFrameworkCore;
using ToolMesh.Domain;

namespace ToolMesh.Infrastructure.Persistence;

public sealed class ToolMeshDbContext : DbContext
{
    public ToolMeshDbContext(DbContextOptions<ToolMeshDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Workspace> Workspaces => Set<Workspace>();
    public DbSet<WorkspaceMember> WorkspaceMembers => Set<WorkspaceMember>();
    public DbSet<WorkspaceInvitation> WorkspaceInvitations => Set<WorkspaceInvitation>();
    public DbSet<IntegrationConnection> IntegrationConnections => Set<IntegrationConnection>();
    public DbSet<McpServer> McpServers => Set<McpServer>();
    public DbSet<McpClient> McpClients => Set<McpClient>();
    public DbSet<McpClientCredential> McpClientCredentials => Set<McpClientCredential>();
    public DbSet<McpTool> McpTools => Set<McpTool>();
    public DbSet<McpDiscoveryRun> McpDiscoveryRuns => Set<McpDiscoveryRun>();
    public DbSet<McpInvocation> McpInvocations => Set<McpInvocation>();
    public DbSet<KnowledgeDocument> KnowledgeDocuments => Set<KnowledgeDocument>();
    public DbSet<KnowledgeDocumentChunk> KnowledgeDocumentChunks => Set<KnowledgeDocumentChunk>();
    public DbSet<KnowledgeIngestionJob> KnowledgeIngestionJobs => Set<KnowledgeIngestionJob>();
    public DbSet<KnowledgeSource> KnowledgeSources => Set<KnowledgeSource>();
    public DbSet<KnowledgeRetrievalTrace> KnowledgeRetrievalTraces => Set<KnowledgeRetrievalTrace>();
    public DbSet<KnowledgeRetrievalTraceCitation> KnowledgeRetrievalTraceCitations =>
        Set<KnowledgeRetrievalTraceCitation>();
    public DbSet<KnowledgeRagEvaluation> KnowledgeRagEvaluations =>
        Set<KnowledgeRagEvaluation>();
    public DbSet<AgentProfile> AgentProfiles => Set<AgentProfile>();
    public DbSet<AgentConversation> AgentConversations => Set<AgentConversation>();
    public DbSet<AgentConversationMessage> AgentConversationMessages => Set<AgentConversationMessage>();
    public DbSet<AgentExecution> AgentExecutions => Set<AgentExecution>();
    public DbSet<AgentExecutionStep> AgentExecutionSteps => Set<AgentExecutionStep>();
    public DbSet<ApprovalPolicy> ApprovalPolicies => Set<ApprovalPolicy>();
    public DbSet<ApprovalRequest> ApprovalRequests => Set<ApprovalRequest>();
    public DbSet<ApprovalDecision> ApprovalDecisions => Set<ApprovalDecision>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnsureAuditEventsAreAppendOnly();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        EnsureAuditEventsAreAppendOnly();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasPostgresExtension("vector");

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Email).IsRequired().HasMaxLength(256);
            entity.HasIndex(x => x.Email).IsUnique();
            entity.Property(x => x.FirstName).IsRequired().HasMaxLength(100);
            entity.Property(x => x.LastName).IsRequired().HasMaxLength(100);
            entity.Property(x => x.PasswordHash).IsRequired();
            entity.Property(x => x.EmailVerificationTokenHash).HasMaxLength(64);
            entity.Property(x => x.PasswordResetTokenHash).HasMaxLength(64);
            entity.HasIndex(x => x.EmailVerificationTokenHash).IsUnique();
            entity.HasIndex(x => x.PasswordResetTokenHash).IsUnique();
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.TokenHash).IsRequired().HasMaxLength(256);
            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.HasIndex(x => x.UserId);
            entity.Property(x => x.CreatedByIp).HasMaxLength(45);
            entity.Property(x => x.RevokedByIp).HasMaxLength(45);
            entity.HasOne(x => x.User)
                .WithMany(x => x.RefreshTokens)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Workspace>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).IsRequired().HasMaxLength(120);
            entity.Property(x => x.Slug).IsRequired().HasMaxLength(120);
            entity.HasIndex(x => x.Slug).IsUnique();
            entity.HasOne(x => x.Owner)
                .WithMany(x => x.OwnedWorkspaces)
                .HasForeignKey(x => x.OwnerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<WorkspaceMember>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.WorkspaceId, x.UserId }).IsUnique();
            entity.HasOne(x => x.Workspace)
                .WithMany(x => x.Members)
                .HasForeignKey(x => x.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.User)
                .WithMany(x => x.WorkspaceMemberships)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WorkspaceInvitation>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Email).IsRequired().HasMaxLength(256);
            entity.Property(x => x.Token).IsRequired().HasMaxLength(100);
            entity.HasIndex(x => new { x.WorkspaceId, x.Email })
                .IsUnique()
                .HasFilter("\"Status\" = 0");
            entity.HasOne(x => x.Workspace)
                .WithMany(x => x.Invitations)
                .HasForeignKey(x => x.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.InvitedByUser)
                .WithMany(x => x.SentInvitations)
                .HasForeignKey(x => x.InvitedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<IntegrationConnection>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.DisplayName).IsRequired().HasMaxLength(120);
            entity.Property(x => x.ExternalAccountId).HasMaxLength(256);
            entity.Property(x => x.AccessTokenEncrypted).HasColumnType("text");
            entity.Property(x => x.RefreshTokenEncrypted).HasColumnType("text");
            entity.Property(x => x.AccessTokenExpiresAtUtc).HasColumnType("timestamp with time zone");
            entity.Property(x => x.RefreshTokenExpiresAtUtc).HasColumnType("timestamp with time zone");
            entity.Property(x => x.Scopes).HasMaxLength(500);
            entity.Property(x => x.HealthMessage).HasMaxLength(500);
            entity.HasIndex(x => new { x.WorkspaceId, x.Provider }).IsUnique();
            entity.HasOne(x => x.Workspace)
                .WithMany(x => x.Integrations)
                .HasForeignKey(x => x.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.User)
                .WithMany(x => x.ConnectedIntegrations)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<McpServer>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).IsRequired().HasMaxLength(120);
            entity.Property(x => x.BaseUrl).HasMaxLength(500);
            entity.Property(x => x.TransportType).IsRequired().HasMaxLength(40);
            entity.Property(x => x.AuthType).HasMaxLength(40);
            entity.Property(x => x.AuthTokenEncrypted).HasColumnType("text");
            entity.HasIndex(x => new { x.WorkspaceId, x.Name }).IsUnique();
            entity.HasOne(x => x.Workspace)
                .WithMany()
                .HasForeignKey(x => x.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.CreatedByUser)
                .WithMany()
                .HasForeignKey(x => x.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<McpClient>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).IsRequired().HasMaxLength(120);
            entity.Property(x => x.ClientId).IsRequired().HasMaxLength(120);
            entity.Property(x => x.DisplayName).HasMaxLength(120);
            entity.Property(x => x.AllowedScopes).HasMaxLength(500);
            entity.HasIndex(x => new { x.WorkspaceId, x.ClientId }).IsUnique();
            entity.HasOne(x => x.Workspace)
                .WithMany()
                .HasForeignKey(x => x.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.CreatedByUser)
                .WithMany()
                .HasForeignKey(x => x.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<McpClientCredential>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.SecretHash).IsRequired();
            entity.Property(x => x.Scheme).IsRequired().HasMaxLength(120);
            entity.Property(x => x.RevokedAt).HasColumnType("timestamp with time zone");
            entity.HasIndex(x => x.ClientId);
            entity.HasOne(x => x.Client)
                .WithMany(x => x.Credentials)
                .HasForeignKey(x => x.ClientId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<McpTool>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Provider).IsRequired().HasMaxLength(80);
            entity.Property(x => x.ToolName).IsRequired().HasMaxLength(120);
            entity.Property(x => x.Description).HasMaxLength(500);
            entity.Property(x => x.InputSchema).HasColumnType("jsonb");
            entity.Property(x => x.OutputSchema).HasColumnType("jsonb");
            entity.Property(x => x.RequiredPermissions).HasMaxLength(200);
            entity.Property(x => x.Version).HasMaxLength(40);
            entity.Property(x => x.HandlerReference).HasMaxLength(200);
            entity.HasIndex(x => new { x.WorkspaceId, x.ToolName }).IsUnique();
            entity.HasOne(x => x.Server)
                .WithMany(x => x.Tools)
                .HasForeignKey(x => x.ServerId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Workspace)
                .WithMany()
                .HasForeignKey(x => x.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<McpInvocation>(entity =>
        {
            entity.HasKey(invocation => invocation.Id);
            entity.Property(invocation => invocation.ToolName).IsRequired().HasMaxLength(120);
            entity.Property(invocation => invocation.ResultSummary).HasMaxLength(4000);
            entity.Property(invocation => invocation.ErrorMessage).HasMaxLength(1000);
            entity.HasIndex(invocation => new { invocation.WorkspaceId, invocation.StartedAtUtc });
            entity.HasIndex(invocation => new { invocation.ClientId, invocation.StartedAtUtc });
            entity.HasOne<McpClient>()
                .WithMany()
                .HasForeignKey(invocation => invocation.ClientId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<McpTool>()
                .WithMany(tool => tool.Invocations)
                .HasForeignKey(invocation => invocation.ToolId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Workspace>()
                .WithMany()
                .HasForeignKey(invocation => invocation.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<McpDiscoveryRun>(entity =>
        {
            entity.HasKey(run => run.Id);
            entity.Property(run => run.ErrorMessage).HasMaxLength(1000);
            entity.HasIndex(run => new { run.WorkspaceId, run.StartedAtUtc });
            entity.HasOne<McpServer>()
                .WithMany(server => server.DiscoveryRuns)
                .HasForeignKey(run => run.ServerId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Workspace>()
                .WithMany()
                .HasForeignKey(run => run.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<KnowledgeDocument>(entity =>
        {
            entity.HasKey(document => document.Id);
            entity.Property(document => document.Name).IsRequired().HasMaxLength(200);
            entity.Property(document => document.Category).IsRequired().HasMaxLength(40).HasDefaultValue("General");
            entity.Property(document => document.VersionNumber).IsRequired().HasDefaultValue(1);
            entity.Property(document => document.IsCurrent).IsRequired().HasDefaultValue(true);
            entity.Property(document => document.IsPrivate).IsRequired().HasDefaultValue(false);
            entity.Property(document => document.ContentType).IsRequired().HasMaxLength(100);
            entity.Property(document => document.SizeBytes).IsRequired();
            entity.Property(document => document.Sha256).IsRequired().HasMaxLength(64);
            entity.Property(document => document.ObjectKey).IsRequired().HasMaxLength(500);
            entity.Property(document => document.SourceRecordId).HasMaxLength(256);
            entity.Property(document => document.SourceUri).HasMaxLength(2000);
            entity.Property(document => document.Status).IsRequired();
            entity.Property(document => document.ProcessingError).HasMaxLength(500);
            entity.HasIndex(document => new { document.WorkspaceId, document.CreatedAt });
            entity.HasIndex(document => new { document.WorkspaceId, document.Category });
            entity.HasIndex(document => new { document.SourceId, document.SourceRecordId });
            entity.HasIndex(document => new { document.WorkspaceId, document.Name, document.VersionNumber })
                .IsUnique();
            entity.HasIndex(document => new { document.WorkspaceId, document.Name })
                .IsUnique()
                .HasFilter("\"IsCurrent\" = TRUE");
            entity.HasIndex(document => document.Sha256);
            entity.HasOne<Workspace>()
                .WithMany()
                .HasForeignKey(document => document.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(document => document.UploadedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(document => document.Source)
                .WithMany()
                .HasForeignKey(document => document.SourceId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<KnowledgeSource>(entity =>
        {
            entity.HasKey(source => source.Id);
            entity.Property(source => source.Provider).IsRequired().HasMaxLength(40);
            entity.Property(source => source.ProviderSourceId).IsRequired().HasMaxLength(256);
            entity.Property(source => source.Name).IsRequired().HasMaxLength(200);
            entity.Property(source => source.SourceUri).HasMaxLength(2000);
            entity.Property(source => source.Status).IsRequired();
            entity.Property(source => source.LastError).HasMaxLength(500);
            entity.Property(source => source.ProviderModifiedAtUtc).HasColumnType("timestamp with time zone");
            entity.Property(source => source.SyncLeaseId);
            entity.Property(source => source.SyncFailureCount).IsRequired();
            entity.HasIndex(source => new { source.WorkspaceId, source.UserId });
            entity.HasIndex(source => new { source.IsActive, source.NextSyncAtUtc });
            entity.HasIndex(source => new { source.IntegrationConnectionId, source.ProviderSourceId })
                .IsUnique()
                .HasFilter("\"IntegrationConnectionId\" IS NOT NULL");
            entity.HasOne(source => source.Workspace)
                .WithMany()
                .HasForeignKey(source => source.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(source => source.IntegrationConnection)
                .WithMany()
                .HasForeignKey(source => source.IntegrationConnectionId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(source => source.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<KnowledgeDocumentChunk>(entity =>
        {
            entity.HasKey(chunk => chunk.Id);
            entity.Property(chunk => chunk.Content).IsRequired().HasColumnType("text");
            entity.Property(chunk => chunk.Embedding).HasColumnType("vector");
            entity.HasIndex(chunk => new { chunk.DocumentId, chunk.Ordinal }).IsUnique();
            entity.HasIndex(chunk => new { chunk.WorkspaceId, chunk.DocumentId });
            // The embedding column has configurable (unbounded) dimensions, and pgvector
            // cannot build HNSW/IVFFlat indexes without fixed dimensions. Similarity search
            // is therefore exact and runs after the workspace/ACL predicates narrow the rows.
            entity.HasOne<KnowledgeDocument>()
                .WithMany()
                .HasForeignKey(chunk => chunk.DocumentId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Workspace>()
                .WithMany()
                .HasForeignKey(chunk => chunk.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<KnowledgeIngestionJob>(entity =>
        {
            entity.HasKey(job => job.Id);
            entity.Property(job => job.Status).IsRequired();
            entity.Property(job => job.AttemptCount).IsRequired();
            entity.Property(job => job.LastError).HasMaxLength(500);
            entity.HasIndex(job => new { job.Status, job.AvailableAtUtc });
            entity.HasIndex(job => job.DocumentId).IsUnique();
            entity.HasOne<KnowledgeDocument>()
                .WithMany()
                .HasForeignKey(job => job.DocumentId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Workspace>()
                .WithMany()
                .HasForeignKey(job => job.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<KnowledgeRetrievalTrace>(entity =>
        {
            entity.HasKey(trace => trace.Id);
            entity.Property(trace => trace.ResultCode).IsRequired().HasMaxLength(40);
            entity.HasIndex(trace => new { trace.WorkspaceId, trace.CreatedAtUtc });
            entity.HasOne<Workspace>()
                .WithMany()
                .HasForeignKey(trace => trace.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(trace => trace.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<KnowledgeRetrievalTraceCitation>(entity =>
        {
            entity.HasKey(citation => citation.Id);
            entity.Property(citation => citation.CitationId).IsRequired().HasMaxLength(10);
            entity.Property(citation => citation.SourceType).IsRequired().HasMaxLength(40);
            entity.Property(citation => citation.SourceId).IsRequired().HasMaxLength(256);
            entity.HasIndex(citation => new { citation.TraceId, citation.CitationId }).IsUnique();
            entity.HasOne<KnowledgeRetrievalTrace>()
                .WithMany(trace => trace.Citations)
                .HasForeignKey(citation => citation.TraceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<KnowledgeRagEvaluation>(entity =>
        {
            entity.HasKey(evaluation => evaluation.Id);
            entity.Property(evaluation => evaluation.CaseResultsJson).HasColumnType("jsonb");
            entity.HasIndex(evaluation => new { evaluation.WorkspaceId, evaluation.CreatedAtUtc });
            entity.HasOne<Workspace>()
                .WithMany()
                .HasForeignKey(evaluation => evaluation.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(evaluation => evaluation.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AgentProfile>(entity =>
        {
            entity.HasKey(profile => profile.Id);
            entity.Property(profile => profile.Name).IsRequired().HasMaxLength(120);
            entity.Property(profile => profile.Description).IsRequired().HasMaxLength(500);
            entity.Property(profile => profile.Instructions).IsRequired().HasColumnType("text");
            entity.Property(profile => profile.ModelProvider).IsRequired().HasMaxLength(40);
            entity.Property(profile => profile.ModelName).IsRequired().HasMaxLength(120);
            entity.Property(profile => profile.AllowedToolNamesJson).IsRequired().HasColumnType("jsonb");
            entity.Property(profile => profile.AllowedKnowledgeSourceIdsJson).HasColumnType("jsonb");
            entity.HasIndex(profile => new { profile.WorkspaceId, profile.Name }).IsUnique();
            entity.HasIndex(profile => profile.CreatedByUserId);
            entity.HasOne<Workspace>()
                .WithMany()
                .HasForeignKey(profile => profile.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(profile => profile.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AgentConversation>(entity =>
        {
            entity.HasKey(conversation => conversation.Id);
            entity.Property(conversation => conversation.Title).IsRequired().HasMaxLength(200);
            entity.HasIndex(conversation => new
            {
                conversation.WorkspaceId,
                conversation.UserId,
                conversation.UpdatedAtUtc
            });
            entity.HasOne<Workspace>()
                .WithMany()
                .HasForeignKey(conversation => conversation.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(conversation => conversation.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<AgentProfile>()
                .WithMany()
                .HasForeignKey(conversation => conversation.AgentProfileId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AgentConversationMessage>(entity =>
        {
            entity.HasKey(message => message.Id);
            entity.Property(message => message.Role).IsRequired().HasMaxLength(20);
            entity.Property(message => message.Content).IsRequired().HasMaxLength(12_000);
            entity.HasIndex(message => new { message.ConversationId, message.CreatedAtUtc });
            entity.HasOne<AgentConversation>()
                .WithMany()
                .HasForeignKey(message => message.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<AgentExecution>()
                .WithMany()
                .HasForeignKey(message => message.ExecutionId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AgentExecution>(entity =>
        {
            entity.HasKey(execution => execution.Id);
            entity.Property(execution => execution.TaskDescription).IsRequired().HasMaxLength(2_000);
            entity.Property(execution => execution.Status).IsRequired().HasMaxLength(30);
            entity.Property(execution => execution.PlanSummaryJson).IsRequired().HasColumnType("jsonb");
            entity.Property(execution => execution.ExecutionPlanEncrypted).HasColumnType("text");
            entity.Property(execution => execution.Result).HasMaxLength(12_000);
            entity.Property(execution => execution.ErrorCode).HasMaxLength(80);
            entity.HasIndex(execution => new { execution.ConversationId, execution.CreatedAtUtc });
            entity.HasIndex(execution => new { execution.WorkspaceId, execution.CreatedAtUtc });
            entity.HasIndex(execution => execution.UserId);
            entity.HasOne<AgentConversation>()
                .WithMany()
                .HasForeignKey(execution => execution.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Workspace>()
                .WithMany()
                .HasForeignKey(execution => execution.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(execution => execution.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AgentProfile>()
                .WithMany()
                .HasForeignKey(execution => execution.AgentProfileId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AgentExecutionStep>(entity =>
        {
            entity.HasKey(step => step.Id);
            entity.Property(step => step.OperationType).IsRequired().HasMaxLength(30);
            entity.Property(step => step.Description).IsRequired().HasMaxLength(500);
            entity.Property(step => step.ToolName).HasMaxLength(120);
            entity.Property(step => step.Status).IsRequired().HasMaxLength(30);
            entity.Property(step => step.ResultSummary).HasMaxLength(4_000);
            entity.Property(step => step.ErrorCode).HasMaxLength(80);
            entity.HasIndex(step => new { step.ExecutionId, step.Sequence }).IsUnique();
            entity.HasOne<AgentExecution>()
                .WithMany()
                .HasForeignKey(step => step.ExecutionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ApprovalPolicy>(entity =>
        {
            entity.HasKey(policy => policy.Id);
            entity.Property(policy => policy.Name).IsRequired().HasMaxLength(120);
            entity.Property(policy => policy.Provider).IsRequired().HasMaxLength(80);
            entity.Property(policy => policy.Operation).IsRequired().HasMaxLength(80);
            entity.Property(policy => policy.MinimumRiskLevel).IsRequired().HasMaxLength(20);
            entity.HasIndex(policy => new
            {
                policy.WorkspaceId,
                policy.Provider,
                policy.Operation,
            }).IsUnique();
            entity.HasOne<Workspace>()
                .WithMany()
                .HasForeignKey(policy => policy.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(policy => policy.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ApprovalRequest>(entity =>
        {
            entity.HasKey(request => request.Id);
            entity.Property(request => request.Provider).IsRequired().HasMaxLength(80);
            entity.Property(request => request.Operation).IsRequired().HasMaxLength(80);
            entity.Property(request => request.ToolIdentifier).IsRequired().HasMaxLength(160);
            entity.Property(request => request.TargetResource).IsRequired().HasMaxLength(500);
            entity.Property(request => request.RiskLevel).IsRequired().HasMaxLength(20);
            entity.Property(request => request.ArgumentsEncrypted).IsRequired().HasColumnType("text");
            entity.Property(request => request.ArgumentsRedacted).IsRequired().HasColumnType("text");
            entity.Property(request => request.ExpectedEffect).IsRequired().HasMaxLength(1_000);
            entity.Property(request => request.Reason).IsRequired().HasMaxLength(1_000);
            entity.Property(request => request.OperationHash).IsRequired().HasMaxLength(64);
            entity.Property(request => request.Status).IsRequired().HasMaxLength(20);
            entity.HasIndex(request => new { request.WorkspaceId, request.Status, request.CreatedAtUtc });
            entity.HasIndex(request => request.RequestedByUserId);
            entity.HasOne<Workspace>()
                .WithMany()
                .HasForeignKey(request => request.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ApprovalPolicy>()
                .WithMany()
                .HasForeignKey(request => request.PolicyId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(request => request.RequestedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AgentProfile>()
                .WithMany()
                .HasForeignKey(request => request.AgentProfileId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<AgentExecution>()
                .WithMany()
                .HasForeignKey(request => request.ExecutionId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<AgentExecutionStep>()
                .WithMany()
                .HasForeignKey(request => request.ExecutionStepId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ApprovalDecision>(entity =>
        {
            entity.HasKey(decision => decision.Id);
            entity.Property(decision => decision.Decision).IsRequired().HasMaxLength(20);
            entity.Property(decision => decision.Comment).HasMaxLength(1_000);
            entity.Property(decision => decision.OperationHashVerified).IsRequired().HasMaxLength(64);
            entity.HasIndex(decision => decision.ApprovalRequestId).IsUnique();
            entity.HasOne<ApprovalRequest>()
                .WithMany(request => request.Decisions)
                .HasForeignKey(decision => decision.ApprovalRequestId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<User>()
                .WithMany()
                .HasForeignKey(decision => decision.DecidedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AuditEvent>(entity =>
        {
            entity.HasKey(auditEvent => auditEvent.Id);
            entity.Property(auditEvent => auditEvent.EventType).IsRequired().HasMaxLength(80);
            entity.Property(auditEvent => auditEvent.Action).IsRequired().HasMaxLength(120);
            entity.Property(auditEvent => auditEvent.TargetType).IsRequired().HasMaxLength(80);
            entity.Property(auditEvent => auditEvent.TargetResource).HasMaxLength(500);
            entity.Property(auditEvent => auditEvent.Provider).HasMaxLength(80);
            entity.Property(auditEvent => auditEvent.Operation).HasMaxLength(120);
            entity.Property(auditEvent => auditEvent.ToolIdentifier).HasMaxLength(160);
            entity.Property(auditEvent => auditEvent.RedactedArgumentsJson)
                .IsRequired()
                .HasColumnType("jsonb");
            entity.Property(auditEvent => auditEvent.RetrievedSourceReferencesJson)
                .IsRequired()
                .HasColumnType("jsonb");
            entity.Property(auditEvent => auditEvent.PolicyDecision).HasMaxLength(80);
            entity.Property(auditEvent => auditEvent.Outcome).IsRequired().HasMaxLength(30);
            entity.Property(auditEvent => auditEvent.FailureClassification).HasMaxLength(100);
            entity.Property(auditEvent => auditEvent.RedactedDetailsJson)
                .IsRequired()
                .HasColumnType("jsonb");
            entity.Property(auditEvent => auditEvent.CorrelationId).IsRequired().HasMaxLength(128);
            entity.HasIndex(auditEvent => new { auditEvent.WorkspaceId, auditEvent.OccurredAtUtc });
            entity.HasIndex(auditEvent => new { auditEvent.WorkspaceId, auditEvent.ActorUserId, auditEvent.OccurredAtUtc });
            entity.HasIndex(auditEvent => new { auditEvent.WorkspaceId, auditEvent.EventType, auditEvent.OccurredAtUtc });
            entity.HasIndex(auditEvent => new { auditEvent.WorkspaceId, auditEvent.CorrelationId });
        });
    }

    private void EnsureAuditEventsAreAppendOnly()
    {
        if (ChangeTracker.Entries<AuditEvent>().Any(entry =>
                entry.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("Audit events are append-only and cannot be changed or deleted.");
        }
    }
}
