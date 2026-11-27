using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ToolMesh.Application.Interfaces;
using ToolMesh.Application.Telemetry;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;

namespace ToolMesh.Application;

public sealed class ApprovalService(
    IApprovalRepository approvalRepository,
    IWorkspaceRepository workspaceRepository,
    IMcpGatewayRepository mcpGatewayRepository,
    IIntegrationCredentialProtector credentialProtector,
    IApprovedToolExecutor approvedToolExecutor,
    IAuditRepository auditRepository,
    IWorkspaceNotificationPublisher? notificationPublisher = null) : IApprovalService
{
    private static readonly IReadOnlyDictionary<string, int> RiskRanks =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["ReadOnly"] = 0,
            ["Low"] = 1,
            ["Medium"] = 2,
            ["High"] = 3,
            ["Critical"] = 4,
        };

    public async Task<IReadOnlyList<ApprovalPolicyDto>> ListPoliciesAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        await EnsureMemberAsync(userId, workspaceId, cancellationToken);
        var policies = await approvalRepository.ListPoliciesAsync(workspaceId, cancellationToken);
        return policies.Select(ToDto).ToArray();
    }

    private static string ToApprovalRisk(McpToolRiskLevel riskLevel) =>
        riskLevel switch
        {
            McpToolRiskLevel.ReadOnly => "ReadOnly",
            McpToolRiskLevel.LowRiskWrite => "Low",
            McpToolRiskLevel.SensitiveWrite => "High",
            McpToolRiskLevel.Destructive => "Critical",
            _ => throw new InvalidOperationException("The MCP tool has an unsupported risk classification."),
        };

    public async Task<ApprovalPolicyDto> SavePolicyAsync(
        Guid userId,
        Guid workspaceId,
        Guid? policyId,
        SaveApprovalPolicyRequest request,
        CancellationToken cancellationToken)
    {
        await EnsureAdministratorAsync(userId, workspaceId, cancellationToken);
        ValidatePolicy(request);
        var provider = request.Provider.Trim().ToLowerInvariant();
        var operation = request.Operation.Trim().ToLowerInvariant();
        var policy = policyId is { } id
            ? await approvalRepository.GetPolicyAsync(workspaceId, id, cancellationToken)
                ?? throw new ApprovalNotFoundException("Approval policy not found.")
            : await approvalRepository.FindPolicyAsync(
                workspaceId,
                provider,
                operation,
                cancellationToken);
        var created = policy is null;

        if (policy is null)
        {
            policy = new ApprovalPolicy
            {
                WorkspaceId = workspaceId,
                CreatedByUserId = userId,
                Name = request.Name.Trim(),
                Provider = provider,
                Operation = operation,
                MinimumRiskLevel = NormalizeRisk(request.MinimumRiskLevel),
                IsEnabled = request.IsEnabled,
                Version = 1,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow,
            };
            await approvalRepository.AddPolicyAsync(policy, cancellationToken);
        }
        else
        {
            policy.Name = request.Name.Trim();
            policy.Provider = provider;
            policy.Operation = operation;
            policy.MinimumRiskLevel = NormalizeRisk(request.MinimumRiskLevel);
            policy.IsEnabled = request.IsEnabled;
            policy.Version = checked(policy.Version + 1);
            policy.UpdatedAtUtc = DateTime.UtcNow;
            await approvalRepository.UpdatePolicyAsync(policy, cancellationToken);
        }

        await RecordAuditAsync(
            userId,
            workspaceId,
            "ApprovalPolicy",
            created ? "Created" : "Updated",
            policy.Id.ToString("D"),
            provider,
            operation,
            null,
            null,
            policy.Version,
            "Succeeded",
            null,
            "{}",
            cancellationToken);
        return ToDto(policy);
    }

    public async Task<IReadOnlyList<ApprovalRequestDto>> ListRequestsAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        var membership = await EnsureMemberAsync(userId, workspaceId, cancellationToken);
        var requests = await approvalRepository.ListRequestsAsync(
            workspaceId,
            userId,
            IsAdministrator(membership.Role),
            cancellationToken);
        return requests.Select(ToDto).ToArray();
    }

    public async Task<ApprovalRequestDto> RequestAsync(
        Guid userId,
        Guid workspaceId,
        CreateApprovalRequest request,
        CancellationToken cancellationToken)
    {
        await EnsureMemberAsync(userId, workspaceId, cancellationToken);
        ValidateOperation(request);
        var provider = request.Provider.Trim().ToLowerInvariant();
        var operation = request.Operation.Trim().ToLowerInvariant();
        var policy = await approvalRepository.FindPolicyAsync(
            workspaceId,
            provider,
            operation,
            cancellationToken);
        if (policy is null || !policy.IsEnabled)
        {
            throw new InvalidOperationException(
                "No enabled approval policy authorizes this operation.");
        }

        if (RiskRank(request.RiskLevel) < RiskRank(policy.MinimumRiskLevel))
        {
            throw new InvalidOperationException(
                "The operation does not meet the policy's minimum risk threshold.");
        }

        var canonicalArguments = CanonicalizeArguments(request.ArgumentsJson);
        await ValidateToolOperationAsync(
            workspaceId,
            request.ToolIdentifier.Trim(),
            provider,
            request.RiskLevel,
            canonicalArguments,
            cancellationToken);
        var normalized = request with
        {
            Provider = provider,
            Operation = operation,
            ToolIdentifier = request.ToolIdentifier.Trim(),
            TargetResource = request.TargetResource.Trim(),
            RiskLevel = NormalizeRisk(request.RiskLevel),
            ArgumentsJson = canonicalArguments,
        };
        var now = DateTime.UtcNow;
        var approvalRequest = new ApprovalRequest
        {
            WorkspaceId = workspaceId,
            PolicyId = policy.Id,
            PolicyVersion = policy.Version,
            RequestedByUserId = userId,
            AgentProfileId = request.AgentProfileId,
            ExecutionId = request.ExecutionId,
            ExecutionStepId = request.ExecutionStepId,
            Provider = normalized.Provider,
            Operation = normalized.Operation,
            ToolIdentifier = normalized.ToolIdentifier,
            TargetResource = normalized.TargetResource,
            RiskLevel = normalized.RiskLevel,
            ArgumentsEncrypted = credentialProtector.Protect(canonicalArguments),
            ArgumentsRedacted = RedactArguments(canonicalArguments),
            ExpectedEffect = RedactText(request.ExpectedEffect.Trim()),
            Reason = RedactText(request.Reason.Trim()),
            OperationHash = ComputeOperationHash(workspaceId, userId, policy.Version, normalized),
            Status = "Pending",
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddHours(24),
        };
        await approvalRepository.AddRequestAsync(approvalRequest, cancellationToken);
        await RecordAuditAsync(
            userId,
            workspaceId,
            "McpOperation",
            "ApprovalRequested",
            approvalRequest.TargetResource,
            approvalRequest.Provider,
            approvalRequest.Operation,
            approvalRequest.ToolIdentifier,
            approvalRequest,
            approvalRequest.PolicyVersion,
            "Pending",
            null,
            approvalRequest.ArgumentsRedacted,
            cancellationToken);
        await PublishNotificationAsync(approvalRequest);
        return ToDto(approvalRequest);
    }

    public async Task<ApprovalRequestDto> DecideAsync(
        Guid userId,
        Guid workspaceId,
        Guid requestId,
        DecideApprovalRequest decisionRequest,
        CancellationToken cancellationToken)
    {
        await EnsureAdministratorAsync(userId, workspaceId, cancellationToken);
        if (!string.Equals(decisionRequest.Decision, "Approved", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(decisionRequest.Decision, "Rejected", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Decision must be Approved or Rejected.");
        }

        if (decisionRequest.Comment?.Length > 1_000)
        {
            throw new ArgumentException("Approval comments cannot exceed 1000 characters.");
        }

        var approvalRequest = await approvalRepository.GetRequestAsync(
            workspaceId,
            requestId,
            cancellationToken)
            ?? throw new ApprovalNotFoundException("Approval request not found.");
        if (approvalRequest.Status != "Pending")
        {
            throw new ApprovalConflictException("The approval request is no longer pending.");
        }

        if (approvalRequest.RequestedByUserId == userId)
        {
            throw new UnauthorizedAccessException("Requesters cannot approve their own operations.");
        }

        if (approvalRequest.ExpiresAtUtc <= DateTime.UtcNow)
        {
            approvalRequest.Status = "Expired";
            await approvalRepository.UpdateRequestAsync(approvalRequest, cancellationToken);
            await PublishNotificationAsync(approvalRequest);
            throw new ApprovalConflictException("The approval request has expired.");
        }

        var policy = await approvalRepository.GetPolicyAsync(
            workspaceId,
            approvalRequest.PolicyId,
            cancellationToken);
        if (policy is null || !policy.IsEnabled || policy.Version != approvalRequest.PolicyVersion)
        {
            approvalRequest.Status = "Invalidated";
            await approvalRepository.UpdateRequestAsync(approvalRequest, cancellationToken);
            await PublishNotificationAsync(approvalRequest);
            throw new ApprovalConflictException(
                "The approval policy changed after this request was created.");
        }

        var canonicalArguments = credentialProtector.Unprotect(
            approvalRequest.ArgumentsEncrypted);
        var operation = ToOperationRequest(approvalRequest, canonicalArguments);
        var expectedHash = ComputeOperationHash(
            workspaceId,
            approvalRequest.RequestedByUserId,
            approvalRequest.PolicyVersion,
            operation);
        if (!HashesMatch(expectedHash, approvalRequest.OperationHash))
        {
            approvalRequest.Status = "Invalidated";
            await approvalRepository.UpdateRequestAsync(approvalRequest, cancellationToken);
            await PublishNotificationAsync(approvalRequest);
            throw new ApprovalConflictException(
                "The approval operation failed its integrity check.");
        }

        var decision = new ApprovalDecision
        {
            ApprovalRequestId = approvalRequest.Id,
            DecidedByUserId = userId,
            Decision = char.ToUpperInvariant(decisionRequest.Decision[0]) +
                decisionRequest.Decision[1..].ToLowerInvariant(),
            Comment = decisionRequest.Comment is null
                ? null
                : RedactText(decisionRequest.Comment.Trim()),
            OperationHashVerified = expectedHash,
            DecidedAtUtc = DateTime.UtcNow,
        };
        try
        {
            await approvalRepository.AddDecisionAsync(
                approvalRequest,
                decision,
                cancellationToken);
        }
        catch (ApprovalDecisionConflictException exception)
        {
            throw new ApprovalConflictException(
                "Another administrator already decided this approval request.",
                exception);
        }

        ToolMeshTelemetry.RecordApprovalDecision(
            decision.Decision,
            Math.Max(0, (decision.DecidedAtUtc - approvalRequest.CreatedAtUtc).TotalMilliseconds));
        await RecordAuditAsync(
            userId,
            workspaceId,
            "McpOperation",
            "ApprovalDecided",
            approvalRequest.TargetResource,
            approvalRequest.Provider,
            approvalRequest.Operation,
            approvalRequest.ToolIdentifier,
            approvalRequest,
            approvalRequest.PolicyVersion,
            decision.Decision,
            null,
            approvalRequest.ArgumentsRedacted,
            cancellationToken);
        await PublishNotificationAsync(approvalRequest);
        return ToDto(approvalRequest);
    }

    public async Task ValidateForExecutionAsync(
        Guid userId,
        Guid workspaceId,
        Guid requestId,
        CreateApprovalRequest currentOperation,
        CancellationToken cancellationToken)
    {
        await EnsureMemberAsync(userId, workspaceId, cancellationToken);
        var approvalRequest = await approvalRepository.GetRequestAsync(
            workspaceId,
            requestId,
            cancellationToken)
            ?? throw new ApprovalNotFoundException("Approval request not found.");
        if (approvalRequest.Status != "Approved" ||
            approvalRequest.ExpiresAtUtc <= DateTime.UtcNow)
        {
            throw new UnauthorizedAccessException(
                "A current, unexpired approval is required for this operation.");
        }

        var policy = await approvalRepository.GetPolicyAsync(
            workspaceId,
            approvalRequest.PolicyId,
            cancellationToken);
        if (policy is null || !policy.IsEnabled || policy.Version != approvalRequest.PolicyVersion)
        {
            throw new ApprovalConflictException("The approval policy is no longer valid.");
        }

        ValidateOperation(currentOperation);
        var canonicalArguments = CanonicalizeArguments(currentOperation.ArgumentsJson);
        var normalized = currentOperation with
        {
            Provider = currentOperation.Provider.Trim().ToLowerInvariant(),
            Operation = currentOperation.Operation.Trim().ToLowerInvariant(),
            ToolIdentifier = currentOperation.ToolIdentifier.Trim(),
            TargetResource = currentOperation.TargetResource.Trim(),
            RiskLevel = NormalizeRisk(currentOperation.RiskLevel),
            ArgumentsJson = canonicalArguments,
        };
        await ValidateToolOperationAsync(
            workspaceId,
            normalized.ToolIdentifier,
            normalized.Provider,
            normalized.RiskLevel,
            canonicalArguments,
            cancellationToken);
        var expectedHash = ComputeOperationHash(
            workspaceId,
            approvalRequest.RequestedByUserId,
            approvalRequest.PolicyVersion,
            normalized);
        if (approvalRequest.RequestedByUserId != userId ||
            !HashesMatch(expectedHash, approvalRequest.OperationHash) ||
            approvalRequest.Provider != normalized.Provider ||
            approvalRequest.Operation != normalized.Operation)
        {
            throw new ApprovalConflictException(
                "Approval is not bound to the exact operation being executed.");
        }
    }

    public async Task<ApprovalRequestDto> ExecuteAsync(
        Guid userId,
        Guid workspaceId,
        Guid requestId,
        CancellationToken cancellationToken)
    {
        await EnsureMemberAsync(userId, workspaceId, cancellationToken);
        var approvalRequest = await approvalRepository.GetRequestAsync(
            workspaceId,
            requestId,
            cancellationToken)
            ?? throw new ApprovalNotFoundException("Approval request not found.");
        if (approvalRequest.Status != "Approved")
        {
            throw new ApprovalConflictException(
                "Only an approved operation that has not started can be executed.");
        }

        var argumentsJson = credentialProtector.Unprotect(approvalRequest.ArgumentsEncrypted);
        var operation = ToOperationRequest(approvalRequest, argumentsJson);
        await ValidateForExecutionAsync(
            userId,
            workspaceId,
            requestId,
            operation,
            cancellationToken);

        var executionStartedAtUtc = DateTime.UtcNow;
        if (!await approvalRepository.TryClaimExecutionAsync(
                workspaceId,
                requestId,
                executionStartedAtUtc,
                cancellationToken))
        {
            throw new ApprovalConflictException(
                "This approved operation has already started or is no longer executable.");
        }

        approvalRequest.Status = "Executing";
        await PublishNotificationAsync(approvalRequest);
        try
        {
            var result = await approvedToolExecutor.InvokeApprovedToolAsync(
                userId,
                workspaceId,
                requestId,
                approvalRequest.Provider,
                approvalRequest.RiskLevel,
                approvalRequest.ToolIdentifier,
                argumentsJson,
                cancellationToken);
            approvalRequest.Status = result.Success ? "Completed" : "UnknownOutcome";
        }
        catch (OperationCanceledException)
        {
            approvalRequest.Status = "UnknownOutcome";
            await approvalRepository.UpdateRequestAsync(
                approvalRequest,
                CancellationToken.None);
            await RecordAuditAsync(
                userId,
                workspaceId,
                "McpOperation",
                "ApprovedOperationExecuted",
                approvalRequest.TargetResource,
                approvalRequest.Provider,
                approvalRequest.Operation,
                approvalRequest.ToolIdentifier,
                approvalRequest,
                approvalRequest.PolicyVersion,
                "UnknownOutcome",
                "ExecutionCancelled",
                approvalRequest.ArgumentsRedacted,
                CancellationToken.None);
            await PublishNotificationAsync(approvalRequest);
            throw;
        }
        catch (Exception)
        {
            approvalRequest.Status = "UnknownOutcome";
            await approvalRepository.UpdateRequestAsync(
                approvalRequest,
                CancellationToken.None);
            await RecordAuditAsync(
                userId,
                workspaceId,
                "McpOperation",
                "ApprovedOperationExecuted",
                approvalRequest.TargetResource,
                approvalRequest.Provider,
                approvalRequest.Operation,
                approvalRequest.ToolIdentifier,
                approvalRequest,
                approvalRequest.PolicyVersion,
                "UnknownOutcome",
                "ExecutionFailure",
                approvalRequest.ArgumentsRedacted,
                CancellationToken.None);
            await PublishNotificationAsync(approvalRequest);
            throw;
        }

        await approvalRepository.UpdateRequestAsync(
            approvalRequest,
            cancellationToken);
        await RecordAuditAsync(
            userId,
            workspaceId,
            "McpOperation",
            "ApprovedOperationExecuted",
            approvalRequest.TargetResource,
            approvalRequest.Provider,
            approvalRequest.Operation,
            approvalRequest.ToolIdentifier,
            approvalRequest,
            approvalRequest.PolicyVersion,
            approvalRequest.Status,
            approvalRequest.Status == "Completed" ? null : "ToolInvocationFailed",
            approvalRequest.ArgumentsRedacted,
            cancellationToken);
        await PublishNotificationAsync(approvalRequest);
        return ToDto(approvalRequest);
    }

    private Task PublishNotificationAsync(ApprovalRequest approvalRequest) =>
        notificationPublisher?.PublishAsync(
            new WorkspaceNotification(
                approvalRequest.WorkspaceId,
                "ApprovalRequest",
                approvalRequest.Id,
                approvalRequest.Status,
                DateTime.UtcNow),
            approvalRequest.RequestedByUserId,
            notifyWorkspaceAdministrators: true,
            CancellationToken.None) ?? Task.CompletedTask;

    private async Task RecordAuditAsync(
        Guid actorUserId,
        Guid workspaceId,
        string targetType,
        string action,
        string? targetResource,
        string? provider,
        string? operation,
        string? toolIdentifier,
        ApprovalRequest? approvalRequest,
        int? policyVersion,
        string outcome,
        string? failureClassification,
        string redactedArgumentsJson,
        CancellationToken cancellationToken)
    {
        var auditEvent = new AuditEvent
        {
            WorkspaceId = workspaceId,
            ActorUserId = actorUserId,
            AgentProfileId = approvalRequest?.AgentProfileId,
            ExecutionId = approvalRequest?.ExecutionId,
            EventType = "Approval",
            Action = action,
            TargetType = targetType,
            TargetResource = targetResource is null ? null : RedactText(targetResource),
            Provider = provider,
            Operation = operation,
            ToolIdentifier = toolIdentifier,
            RedactedArgumentsJson = redactedArgumentsJson,
            PolicyDecision = outcome,
            ApprovalRequestId = approvalRequest?.Id,
            PolicyVersion = policyVersion,
            Outcome = outcome,
            FailureClassification = failureClassification,
            CorrelationId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N"),
            OccurredAtUtc = DateTime.UtcNow,
        };
        await auditRepository.AddAsync(auditEvent, cancellationToken);
    }

    private async Task<WorkspaceMember> EnsureMemberAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken) =>
        await workspaceRepository.GetMembershipAsync(
            workspaceId,
            userId,
            cancellationToken)
        ?? throw new UnauthorizedAccessException("You are not a member of this workspace.");

    private async Task EnsureAdministratorAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        var membership = await EnsureMemberAsync(userId, workspaceId, cancellationToken);
        if (!IsAdministrator(membership.Role))
        {
            throw new UnauthorizedAccessException(
                "Only workspace owners and administrators can manage approval policies and decisions.");
        }
    }

    private static void ValidatePolicy(SaveApprovalPolicyRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 120 ||
            string.IsNullOrWhiteSpace(request.Provider) || request.Provider.Trim().Length > 80 ||
            string.IsNullOrWhiteSpace(request.Operation) || request.Operation.Trim().Length > 80 ||
            !RiskRanks.ContainsKey(request.MinimumRiskLevel.Trim()))
        {
            throw new ArgumentException("Approval policy fields are invalid.");
        }
    }

    private static void ValidateOperation(CreateApprovalRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Provider) || request.Provider.Trim().Length > 80 ||
            string.IsNullOrWhiteSpace(request.Operation) || request.Operation.Trim().Length > 80 ||
            string.IsNullOrWhiteSpace(request.ToolIdentifier) || request.ToolIdentifier.Trim().Length > 160 ||
            !string.Equals(
                request.Operation.Trim(),
                request.ToolIdentifier.Trim(),
                StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrWhiteSpace(request.TargetResource) || request.TargetResource.Trim().Length > 500 ||
            !RiskRanks.ContainsKey(request.RiskLevel.Trim()) ||
            string.IsNullOrWhiteSpace(request.ExpectedEffect) || request.ExpectedEffect.Trim().Length > 1_000 ||
            string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 1_000 ||
            string.IsNullOrWhiteSpace(request.ArgumentsJson) || request.ArgumentsJson.Length > 10_000)
        {
            throw new ArgumentException("The proposed operation is invalid or exceeds supported limits.");
        }
    }

    private async Task ValidateToolOperationAsync(
        Guid workspaceId,
        string toolIdentifier,
        string provider,
        string riskLevel,
        string canonicalArguments,
        CancellationToken cancellationToken)
    {
        var tool = await mcpGatewayRepository.GetToolByNameAsync(
            workspaceId,
            toolIdentifier,
            cancellationToken)
            ?? throw new InvalidOperationException("The proposed MCP tool is unavailable.");
        if (!tool.Enabled ||
            !string.Equals(tool.Provider, provider, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(
                ToApprovalRisk(tool.RiskLevel),
                NormalizeRisk(riskLevel),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                "The proposed operation no longer matches an enabled MCP tool and its risk classification.");
        }

        var server = await mcpGatewayRepository.GetServerByIdAsync(
            tool.ServerId,
            cancellationToken);
        if (server is null ||
            server.WorkspaceId != workspaceId ||
            !server.IsEnabled ||
            server.Status != McpServerStatus.Healthy)
        {
            throw new InvalidOperationException(
                "The MCP server is unavailable for approval or execution.");
        }

        var arguments = JsonSerializer.Deserialize<Dictionary<string, object?>>(
            canonicalArguments)
            ?? throw new ArgumentException("Operation arguments must be a JSON object.");
        var schemaError = McpInputSchemaValidator.Validate(tool.InputSchema, arguments);
        if (schemaError is not null)
        {
            throw new ArgumentException($"Operation arguments are invalid: {schemaError}");
        }
    }

    private static int RiskRank(string riskLevel) =>
        RiskRanks.TryGetValue(riskLevel.Trim(), out var rank)
            ? rank
            : throw new ArgumentException("Unsupported risk level.");

    private static string NormalizeRisk(string riskLevel) =>
        RiskRanks.Keys.First(key => string.Equals(key, riskLevel.Trim(), StringComparison.OrdinalIgnoreCase));

    private static string CanonicalizeArguments(string argumentsJson)
    {
        try
        {
            using var document = JsonDocument.Parse(argumentsJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new ArgumentException("Operation arguments must be a JSON object.");
            }

            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                WriteCanonical(writer, document.RootElement);
            }

            return Encoding.UTF8.GetString(stream.ToArray());
        }
        catch (JsonException exception)
        {
            throw new ArgumentException("Operation arguments must be valid JSON.", nameof(argumentsJson), exception);
        }
    }

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in value.EnumerateObject().OrderBy(
                             property => property.Name,
                             StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonical(writer, property.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray())
                {
                    WriteCanonical(writer, item);
                }

                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }

    private static string RedactArguments(string canonicalArguments) =>
        AuditDataRedactor.RedactJson(canonicalArguments);

    private static string RedactText(string text)
    {
        foreach (var sensitiveWord in new[] { "token", "secret", "password", "authorization" })
        {
            var searchIndex = 0;
            while ((searchIndex = text.IndexOf(sensitiveWord, searchIndex, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                var separator = text.IndexOfAny(['=', ':'], searchIndex + sensitiveWord.Length);
                if (separator < 0 || separator - searchIndex > sensitiveWord.Length + 4)
                {
                    searchIndex += sensitiveWord.Length;
                    continue;
                }

                var end = text.IndexOfAny([',', ' ', '\n', '\r'], separator + 1);
                if (end < 0)
                {
                    end = text.Length;
                }

                text = text[..(separator + 1)] + "[REDACTED]" + text[end..];
                searchIndex = separator + 10;
            }
        }

        return text;
    }

    private static string ComputeOperationHash(
        Guid workspaceId,
        Guid requesterId,
        int policyVersion,
        CreateApprovalRequest operation)
    {
        var canonical = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["agentProfileId"] = operation.AgentProfileId?.ToString("N") ?? string.Empty,
            ["arguments"] = operation.ArgumentsJson,
            ["executionId"] = operation.ExecutionId?.ToString("N") ?? string.Empty,
            ["executionStepId"] = operation.ExecutionStepId?.ToString("N") ?? string.Empty,
            ["operation"] = operation.Operation,
            ["policyVersion"] = policyVersion.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["provider"] = operation.Provider,
            ["requesterId"] = requesterId.ToString("N"),
            ["riskLevel"] = operation.RiskLevel,
            ["targetResource"] = operation.TargetResource,
            ["toolIdentifier"] = operation.ToolIdentifier,
            ["workspaceId"] = workspaceId.ToString("N"),
        };
        return Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(JsonSerializer.Serialize(canonical))));
    }

    private static bool HashesMatch(string expectedHash, string actualHash)
    {
        try
        {
            return CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(expectedHash),
                Convert.FromHexString(actualHash));
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static CreateApprovalRequest ToOperationRequest(
        ApprovalRequest request,
        string canonicalArguments) =>
        new(
            request.Provider,
            request.Operation,
            request.ToolIdentifier,
            request.TargetResource,
            request.RiskLevel,
            canonicalArguments,
            request.ExpectedEffect,
            request.Reason,
            request.AgentProfileId,
            request.ExecutionId,
            request.ExecutionStepId);

    private static ApprovalPolicyDto ToDto(ApprovalPolicy policy) =>
        new(
            policy.Id,
            policy.WorkspaceId,
            policy.Name,
            policy.Provider,
            policy.Operation,
            policy.MinimumRiskLevel,
            policy.Version,
            policy.IsEnabled,
            policy.CreatedAtUtc,
            policy.UpdatedAtUtc);

    private static ApprovalRequestDto ToDto(ApprovalRequest request) =>
        new(
            request.Id,
            request.WorkspaceId,
            request.PolicyId,
            request.PolicyVersion,
            request.RequestedByUserId,
            request.AgentProfileId,
            request.ExecutionId,
            request.ExecutionStepId,
            request.Provider,
            request.Operation,
            request.ToolIdentifier,
            request.TargetResource,
            request.RiskLevel,
            request.ArgumentsRedacted,
            request.ExpectedEffect,
            request.Reason,
            request.OperationHash,
            request.Status,
            request.CreatedAtUtc,
            request.ExpiresAtUtc,
            request.Decisions
                .OrderBy(decision => decision.DecidedAtUtc)
                .Select(decision => new ApprovalDecisionDto(
                    decision.Id,
                    decision.DecidedByUserId,
                    decision.Decision,
                    decision.Comment,
                    decision.OperationHashVerified,
                    decision.DecidedAtUtc))
                .ToArray());

    private static bool IsAdministrator(WorkspaceRole role) =>
        role is WorkspaceRole.Owner or WorkspaceRole.Administrator;
}

public sealed class ApprovalConflictException(string message, Exception? innerException = null)
    : Exception(message, innerException);

public sealed class ApprovalDecisionConflictException(string message, Exception? innerException = null)
    : Exception(message, innerException);

public sealed class ApprovalNotFoundException(string message)
    : Exception(message);
