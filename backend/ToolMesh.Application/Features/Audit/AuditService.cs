using System.Text;
using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Application;

public sealed class AuditService(
    IAuditRepository auditRepository,
    IWorkspaceRepository workspaceRepository) : IAuditService
{
    private const int MaximumPageSize = 200;
    private const int MaximumExportRows = 10_000;

    public async Task<AuditEventPageDto> ListAsync(
        Guid userId,
        Guid workspaceId,
        AuditQueryRequest request,
        CancellationToken cancellationToken)
    {
        var filter = await AuthorizeAndBuildFilterAsync(
            userId,
            workspaceId,
            request,
            cancellationToken);
        var offset = checked((request.Page - 1) * request.PageSize);
        var items = await auditRepository.ListAsync(
            filter,
            offset,
            request.PageSize,
            cancellationToken);
        var totalCount = await auditRepository.CountAsync(filter, cancellationToken);
        return new AuditEventPageDto(
            items.Select(ToDto).ToArray(),
            totalCount,
            request.Page,
            request.PageSize);
    }

    public async Task<string> ExportCsvAsync(
        Guid userId,
        Guid workspaceId,
        AuditQueryRequest request,
        CancellationToken cancellationToken)
    {
        var filter = await AuthorizeAndBuildFilterAsync(
            userId,
            workspaceId,
            request,
            cancellationToken);
        var totalCount = await auditRepository.CountAsync(filter, cancellationToken);
        if (totalCount > MaximumExportRows)
        {
            throw new ArgumentException("The audit export exceeds 10,000 rows; narrow the filters before exporting.");
        }

        var events = await auditRepository.ListAsync(
            filter,
            0,
            MaximumExportRows + 1,
            cancellationToken);
        if (events.Count > MaximumExportRows)
        {
            throw new ArgumentException("The audit export exceeds 10,000 rows; narrow the filters before exporting.");
        }

        var csv = new StringBuilder();
        csv.AppendLine("Id,OccurredAtUtc,ActorUserId,McpClientId,AgentProfileId,ExecutionId,ConversationId,EventType,Action,TargetType,TargetResource,Provider,Operation,ToolIdentifier,RedactedArgumentsJson,RetrievedSourceReferencesJson,PolicyDecision,ApprovalRequestId,PolicyVersion,Outcome,FailureClassification,CorrelationId,RedactedDetailsJson");
        foreach (var auditEvent in events)
        {
            var fields = new string?[]
            {
                auditEvent.Id.ToString("D"),
                auditEvent.OccurredAtUtc.ToString("O"),
                auditEvent.ActorUserId?.ToString("D"),
                auditEvent.McpClientId?.ToString("D"),
                auditEvent.AgentProfileId?.ToString("D"),
                auditEvent.ExecutionId?.ToString("D"),
                auditEvent.ConversationId?.ToString("D"),
                auditEvent.EventType,
                auditEvent.Action,
                auditEvent.TargetType,
                auditEvent.TargetResource,
                auditEvent.Provider,
                auditEvent.Operation,
                auditEvent.ToolIdentifier,
                auditEvent.RedactedArgumentsJson,
                auditEvent.RetrievedSourceReferencesJson,
                auditEvent.PolicyDecision,
                auditEvent.ApprovalRequestId?.ToString("D"),
                auditEvent.PolicyVersion?.ToString(System.Globalization.CultureInfo.InvariantCulture),
                auditEvent.Outcome,
                auditEvent.FailureClassification,
                auditEvent.CorrelationId,
                auditEvent.RedactedDetailsJson,
            };
            csv.AppendLine(string.Join(",", fields.Select(EscapeCsv)));
            if (csv.Length > 20_000_000)
            {
                throw new ArgumentException("The audit export exceeds the 20 MB safety limit; narrow the filters.");
            }
        }

        return csv.ToString();
    }

    private async Task<AuditEventFilter> AuthorizeAndBuildFilterAsync(
        Guid userId,
        Guid workspaceId,
        AuditQueryRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Page is < 1 or > 1_000_000 || request.PageSize is < 1 or > MaximumPageSize)
        {
            throw new ArgumentException("Audit page must be from 1 to 1,000,000 and page size must be from 1 to 200.");
        }

        if (request.FromUtc is { } fromUtc && request.ToUtc is { } toUtc && fromUtc > toUtc)
        {
            throw new ArgumentException("Audit start time must not be after the end time.");
        }

        ValidateFilterLength(request.EventType, 80, nameof(request.EventType));
        ValidateFilterLength(request.Action, 120, nameof(request.Action));
        ValidateFilterLength(request.CorrelationId, 128, nameof(request.CorrelationId));

        var membership = await workspaceRepository.GetMembershipAsync(
            workspaceId,
            userId,
            cancellationToken);
        if (membership is null || membership.Role is not WorkspaceRole.Owner and
            not WorkspaceRole.Administrator and not WorkspaceRole.Auditor)
        {
            throw new UnauthorizedAccessException("Only workspace administrators and auditors can access audit history.");
        }

        return new AuditEventFilter(
            workspaceId,
            request.ActorUserId,
            Normalize(request.EventType),
            Normalize(request.Action),
            Normalize(request.CorrelationId),
            request.FromUtc?.ToUniversalTime(),
            request.ToUtc?.ToUniversalTime());
    }

    private static void ValidateFilterLength(string? value, int maximumLength, string name)
    {
        if (value?.Length > maximumLength)
        {
            throw new ArgumentException($"{name} cannot exceed {maximumLength} characters.");
        }
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string EscapeCsv(string? value)
    {
        var text = value ?? string.Empty;
        if (text.Length > 0 && text[0] is '=' or '+' or '-' or '@')
        {
            text = $"'{text}";
        }

        return $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    private static AuditEventDto ToDto(AuditEvent auditEvent) => new(
        auditEvent.Id,
        auditEvent.WorkspaceId,
        auditEvent.ActorUserId,
        auditEvent.McpClientId,
        auditEvent.AgentProfileId,
        auditEvent.ExecutionId,
        auditEvent.ConversationId,
        auditEvent.EventType,
        auditEvent.Action,
        auditEvent.TargetType,
        auditEvent.TargetResource,
        auditEvent.Provider,
        auditEvent.Operation,
        auditEvent.ToolIdentifier,
        auditEvent.RedactedArgumentsJson,
        auditEvent.RetrievedSourceReferencesJson,
        auditEvent.PolicyDecision,
        auditEvent.ApprovalRequestId,
        auditEvent.PolicyVersion,
        auditEvent.Outcome,
        auditEvent.FailureClassification,
        auditEvent.RedactedDetailsJson,
        auditEvent.CorrelationId,
        auditEvent.OccurredAtUtc);
}
