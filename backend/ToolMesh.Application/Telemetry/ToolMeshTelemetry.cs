using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ToolMesh.Application.Telemetry;

public static class ToolMeshTelemetry
{
    public const string InstrumentationName = "ToolMesh.Application";

    private static readonly Meter Meter = new(InstrumentationName);
    private static readonly Counter<long> McpInvocations = Meter.CreateCounter<long>(
        "toolmesh.mcp.invocations",
        unit: "{invocation}",
        description: "MCP tool invocation outcomes.");
    private static readonly Histogram<double> McpInvocationDuration = Meter.CreateHistogram<double>(
        "toolmesh.mcp.invocation.duration",
        unit: "ms",
        description: "MCP tool invocation duration.");
    private static readonly Counter<long> AgentExecutions = Meter.CreateCounter<long>(
        "toolmesh.agent.executions",
        unit: "{execution}",
        description: "Agent execution outcomes.");
    private static readonly Histogram<double> AgentExecutionDuration = Meter.CreateHistogram<double>(
        "toolmesh.agent.execution.duration",
        unit: "ms",
        description: "Agent execution duration.");
    private static readonly Counter<long> KnowledgeSearches = Meter.CreateCounter<long>(
        "toolmesh.knowledge.searches",
        unit: "{search}",
        description: "Authorized knowledge retrieval attempts.");
    private static readonly Histogram<double> KnowledgeSearchDuration = Meter.CreateHistogram<double>(
        "toolmesh.knowledge.search.duration",
        unit: "ms",
        description: "Authorized knowledge retrieval duration.");
    private static readonly Counter<long> ApprovalDecisions = Meter.CreateCounter<long>(
        "toolmesh.approval.decisions",
        unit: "{decision}",
        description: "Approval decisions by outcome.");
    private static readonly Histogram<double> ApprovalWaitDuration = Meter.CreateHistogram<double>(
        "toolmesh.approval.wait.duration",
        unit: "ms",
        description: "Time from approval request creation to decision.");
    private static readonly Counter<long> AgentRecoveryAttempts = Meter.CreateCounter<long>(
        "toolmesh.agent.recovery.attempts",
        unit: "{attempt}",
        description: "User-initiated agent recovery attempts.");
    private static readonly Counter<long> WorkerFailures = Meter.CreateCounter<long>(
        "toolmesh.worker.failures",
        unit: "{failure}",
        description: "Transient worker polling failures by dependency category.");
    private static readonly Counter<long> IntegrationHealthChecks = Meter.CreateCounter<long>(
        "toolmesh.integration.health_checks",
        unit: "{check}",
        description: "Integration health-check outcomes by provider.");
    private static readonly Counter<long> DocumentIngestions = Meter.CreateCounter<long>(
        "toolmesh.document.ingestions",
        unit: "{document}",
        description: "Document ingestion outcomes.");
    private static readonly Histogram<double> DocumentIngestionDuration = Meter.CreateHistogram<double>(
        "toolmesh.document.ingestion.duration",
        unit: "ms",
        description: "Document ingestion job duration.");
    private static readonly Counter<long> McpServerDiscoveryChecks = Meter.CreateCounter<long>(
        "toolmesh.mcp.server.discovery_checks",
        unit: "{check}",
        description: "MCP server discovery connectivity outcomes.");
    private static readonly Histogram<double> McpServerDiscoveryDuration = Meter.CreateHistogram<double>(
        "toolmesh.mcp.server.discovery.duration",
        unit: "ms",
        description: "MCP server discovery connectivity check duration.");
    private static readonly Counter<long> IntegrationSyncRetries = Meter.CreateCounter<long>(
        "toolmesh.integration.sync.retries",
        unit: "{retry}",
        description: "Scheduled and exhausted connected-source synchronization retries.");
    private static readonly Counter<long> AuditEventsPruned = Meter.CreateCounter<long>(
        "toolmesh.audit.events.pruned",
        unit: "{event}",
        description: "Audit events removed by the configured retention policy.");
    private static long _workerLastSuccessfulPollTimestamp;
    private static long _documentIngestionQueueDepth;
    private static long _sourceSyncQueueDepth;

    static ToolMeshTelemetry()
    {
        Meter.CreateObservableGauge(
            "toolmesh.worker.last_successful_poll.timestamp",
            () => Interlocked.Read(ref _workerLastSuccessfulPollTimestamp),
            unit: "s",
            description: "Unix timestamp of the last successful worker queue poll.");
        Meter.CreateObservableGauge(
            "toolmesh.worker.queue.depth",
            ObserveQueueDepths,
            unit: "{job}",
            description: "Due or expired-lease document ingestion and source synchronization jobs.");
    }

    public static void RecordMcpInvocation(
        string executionKind,
        string riskLevel,
        string outcome,
        double durationMilliseconds)
    {
        var tags = new TagList
        {
            { "toolmesh.execution_kind", executionKind },
            { "toolmesh.risk_level", riskLevel },
            { "toolmesh.outcome", outcome },
        };
        McpInvocations.Add(1, tags);
        McpInvocationDuration.Record(durationMilliseconds, tags);
    }

    public static void RecordAgentExecution(string outcome, double durationMilliseconds)
    {
        var tags = new TagList { { "toolmesh.outcome", outcome } };
        AgentExecutions.Add(1, tags);
        AgentExecutionDuration.Record(durationMilliseconds, tags);
    }

    public static void RecordWorkerPoll() =>
        Interlocked.Exchange(
            ref _workerLastSuccessfulPollTimestamp,
            DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    public static void RecordWorkerQueueDepth(long ingestion, long sourceSync)
    {
        Interlocked.Exchange(ref _documentIngestionQueueDepth, ingestion);
        Interlocked.Exchange(ref _sourceSyncQueueDepth, sourceSync);
    }

    public static void RecordKnowledgeSearch(string outcome, double durationMilliseconds)
    {
        var tags = new TagList { { "toolmesh.outcome", outcome } };
        KnowledgeSearches.Add(1, tags);
        KnowledgeSearchDuration.Record(durationMilliseconds, tags);
    }

    public static void RecordApprovalDecision(string outcome, double waitMilliseconds)
    {
        var tags = new TagList { { "toolmesh.outcome", outcome } };
        ApprovalDecisions.Add(1, tags);
        ApprovalWaitDuration.Record(waitMilliseconds, tags);
    }

    public static void RecordAgentRecoveryAttempt(int attempt)
    {
        var tags = new TagList { { "toolmesh.recovery_attempt", attempt } };
        AgentRecoveryAttempts.Add(1, tags);
    }

    public static void RecordWorkerFailure(string failureKind) =>
        WorkerFailures.Add(
            1,
            new TagList { { "toolmesh.failure_kind", failureKind } });

    public static void RecordIntegrationHealthCheck(string provider, string outcome)
    {
        var tags = new TagList
        {
            { "toolmesh.provider", provider },
            { "toolmesh.outcome", outcome },
        };
        IntegrationHealthChecks.Add(1, tags);
    }

    public static void RecordDocumentIngestion(string outcome, double durationMilliseconds)
    {
        var tags = new TagList { { "toolmesh.outcome", outcome } };
        DocumentIngestions.Add(1, tags);
        DocumentIngestionDuration.Record(durationMilliseconds, tags);
    }

    public static void RecordMcpServerDiscovery(string outcome, double durationMilliseconds)
    {
        var tags = new TagList { { "toolmesh.outcome", outcome } };
        McpServerDiscoveryChecks.Add(1, tags);
        McpServerDiscoveryDuration.Record(durationMilliseconds, tags);
    }

    public static void RecordIntegrationSyncRetry(string outcome) =>
        IntegrationSyncRetries.Add(
            1,
            new TagList { { "toolmesh.outcome", outcome } });

    public static void RecordAuditEventsPruned(long count)
    {
        if (count > 0)
        {
            AuditEventsPruned.Add(count);
        }
    }

    private static IEnumerable<Measurement<long>> ObserveQueueDepths()
    {
        yield return new Measurement<long>(
            Interlocked.Read(ref _documentIngestionQueueDepth),
            new KeyValuePair<string, object?>("toolmesh.queue", "document_ingestion"));
        yield return new Measurement<long>(
            Interlocked.Read(ref _sourceSyncQueueDepth),
            new KeyValuePair<string, object?>("toolmesh.queue", "source_sync"));
    }
}
