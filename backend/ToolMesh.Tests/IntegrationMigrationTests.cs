using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Pgvector.EntityFrameworkCore;
using ToolMesh.Infrastructure.Persistence;

namespace ToolMesh.Tests;

public sealed class IntegrationMigrationTests
{
    [Fact]
    public void Migration_history_discovers_mcp_integration_and_knowledge_migrations()
    {
        var options = new DbContextOptionsBuilder<ToolMeshDbContext>()
            .UseNpgsql(
                "Host=localhost;Database=toolmesh;Username=toolmesh;Password=unused",
                postgres => postgres.UseVector())
            .Options;
        using var dbContext = new ToolMeshDbContext(options);

        var migrations = dbContext.Database.GetMigrations().ToArray();

        Assert.Contains("20261113030000_Phase4McpGateway", migrations);
        Assert.Contains("20261114010000_Phase3GitHubTokenLifecycle", migrations);
        Assert.Contains("20261114020000_Phase5KnowledgeDocuments", migrations);
        Assert.Contains("20261114030000_Phase4McpClientCredentialLifecycle", migrations);
        Assert.Contains("20261114040000_Phase5VectorEmbeddings", migrations);
        Assert.Contains("20261114050000_Phase5DocumentMetadataAndAccess", migrations);
        Assert.Contains("20261114060000_Phase4McpInvocationHistory", migrations);
        Assert.Contains("20261114070000_Phase4McpServerLifecycle", migrations);
        Assert.Contains("20261114080000_Phase5ConnectedNotionSources", migrations);
        Assert.Contains("20261114090000_Phase6RetrievalTraces", migrations);
        Assert.Contains("20261115010000_Phase6ConfigurableEmbeddingDimensions", migrations);
        Assert.Contains("20261115020000_Phase7AgentProfiles", migrations);
        Assert.Contains("20261115030000_Phase7AgentConversations", migrations);
        Assert.Contains("20261115040000_Phase8Approvals", migrations);
        Assert.Contains("20261115050000_Phase9ExecutionRecovery", migrations);
        Assert.Contains("20261115060000_Phase10AuditEvents", migrations);
        Assert.Contains("20261117010000_BoundedKnowledgeSourceRetries", migrations);
        Assert.Contains("20261117020000_AgentKnowledgeSourceAllowlist", migrations);
        Assert.Contains("20261118010000_AuditRetention", migrations);
        Assert.Contains("20261117030000_Phase6RagEvaluations", migrations);

        var script = dbContext.GetService<IMigrator>().GenerateScript();
        Assert.Contains("CREATE TABLE \"McpServers\"", script, StringComparison.Ordinal);
        Assert.Contains("\"AccessTokenExpiresAtUtc\"", script, StringComparison.Ordinal);
        Assert.Contains("\"RefreshTokenExpiresAtUtc\"", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"KnowledgeDocuments\"", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"KnowledgeIngestionJobs\"", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"KnowledgeDocumentChunks\"", script, StringComparison.Ordinal);
        Assert.Contains("USING hnsw", script, StringComparison.Ordinal);
        Assert.Contains("\"VersionNumber\"", script, StringComparison.Ordinal);
        Assert.Contains("\"IsPrivate\"", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"McpInvocations\"", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"KnowledgeSources\"", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"KnowledgeRetrievalTraces\"", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"KnowledgeRetrievalTraceCitations\"", script, StringComparison.Ordinal);
        Assert.Contains("\"SourceRecordId\"", script, StringComparison.Ordinal);
        Assert.Contains("\"SyncLeaseId\"", script, StringComparison.Ordinal);
        Assert.Contains("ADD \"SyncFailureCount\" integer", script, StringComparison.Ordinal);
        Assert.Contains("ADD \"RevokedAt\" timestamp with time zone", script, StringComparison.Ordinal);
        Assert.Contains("ALTER COLUMN \"Embedding\" TYPE vector USING", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"AgentProfiles\"", script, StringComparison.Ordinal);
        Assert.Contains("ADD \"AllowedKnowledgeSourceIdsJson\" jsonb", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"KnowledgeRagEvaluations\"", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"AgentConversations\"", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"AgentExecutions\"", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"AgentExecutionSteps\"", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"ApprovalPolicies\"", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"ApprovalRequests\"", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"ApprovalDecisions\"", script, StringComparison.Ordinal);
        Assert.Contains("ADD \"ExecutionPlanEncrypted\" text", script, StringComparison.Ordinal);
        Assert.Contains("ADD \"RecoveryAttempts\" integer", script, StringComparison.Ordinal);
        Assert.Contains("ADD \"RecoveryAvailableAtUtc\" timestamp with time zone", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"AuditEvents\"", script, StringComparison.Ordinal);
        Assert.Contains("TR_AuditEvents_AppendOnly", script, StringComparison.Ordinal);
        Assert.Contains("Audit events are append-only", script, StringComparison.Ordinal);
        Assert.Contains("toolmesh_prune_audit_events", script, StringComparison.Ordinal);
        Assert.Contains("Audit retention must be between 30 and 3650 days", script, StringComparison.Ordinal);
        Assert.Contains("current_user = (", script, StringComparison.Ordinal);
        Assert.Contains("LIMIT 5000", script, StringComparison.Ordinal);
    }
}
