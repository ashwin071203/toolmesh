using ToolMesh.Application.Interfaces;
using ToolMesh.Domain;
using ToolMesh.Domain.Enums;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ToolMesh.Application;

public sealed class AgentProfileService(
    IAgentProfileRepository profileRepository,
    IWorkspaceRepository workspaceRepository) : IAgentProfileService
{
    private const int MaximumInstructionsLength = 10_000;

    public async Task<IReadOnlyList<AgentProfileDto>> ListAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        await EnsureMemberAsync(userId, workspaceId, cancellationToken);
        var profiles = await profileRepository.ListAsync(workspaceId, cancellationToken);
        return profiles.Select(ToDto).ToArray();
    }

    public async Task<AgentProfileDto> GetAsync(
        Guid userId,
        Guid workspaceId,
        Guid profileId,
        CancellationToken cancellationToken)
    {
        await EnsureMemberAsync(userId, workspaceId, cancellationToken);
        var profile = await GetProfileAsync(workspaceId, profileId, cancellationToken);
        return ToDto(profile);
    }

    public async Task<AgentProfileDto> CreateAsync(
        Guid userId,
        Guid workspaceId,
        SaveAgentProfileRequest request,
        CancellationToken cancellationToken)
    {
        await EnsureManagerAsync(userId, workspaceId, cancellationToken);
        Validate(request);

        var now = DateTime.UtcNow;
        var profile = new AgentProfile
        {
            WorkspaceId = workspaceId,
            CreatedByUserId = userId,
            Name = request.Name.Trim(),
            Description = request.Description.Trim(),
            Instructions = request.Instructions.Trim(),
            ModelProvider = request.ModelProvider.Trim().ToLowerInvariant(),
            ModelName = request.ModelName.Trim(),
            AllowedToolNamesJson = JsonSerializer.Serialize(NormalizeAllowedTools(request.AllowedToolNames)),
            AllowedKnowledgeSourceIdsJson = request.AllowedKnowledgeSourceIds is null
                ? null
                : JsonSerializer.Serialize(NormalizeSourceIds(request.AllowedKnowledgeSourceIds)),
            Temperature = request.Temperature,
            MaximumTokens = request.MaximumTokens,
            MaximumToolCalls = request.MaximumToolCalls,
            MaximumIterations = request.MaximumIterations,
            ExecutionTimeoutSeconds = request.ExecutionTimeoutSeconds,
            IsEnabled = request.IsEnabled,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        await profileRepository.AddAsync(profile, cancellationToken);
        return ToDto(profile);
    }

    public async Task<AgentProfileDto> UpdateAsync(
        Guid userId,
        Guid workspaceId,
        Guid profileId,
        SaveAgentProfileRequest request,
        CancellationToken cancellationToken)
    {
        await EnsureManagerAsync(userId, workspaceId, cancellationToken);
        Validate(request);

        var profile = await GetProfileAsync(workspaceId, profileId, cancellationToken);
        profile.Name = request.Name.Trim();
        profile.Description = request.Description.Trim();
        profile.Instructions = request.Instructions.Trim();
        profile.ModelProvider = request.ModelProvider.Trim().ToLowerInvariant();
        profile.ModelName = request.ModelName.Trim();
        profile.AllowedToolNamesJson = JsonSerializer.Serialize(NormalizeAllowedTools(request.AllowedToolNames));
        profile.AllowedKnowledgeSourceIdsJson = request.AllowedKnowledgeSourceIds is null
            ? null
            : JsonSerializer.Serialize(NormalizeSourceIds(request.AllowedKnowledgeSourceIds));
        profile.Temperature = request.Temperature;
        profile.MaximumTokens = request.MaximumTokens;
        profile.MaximumToolCalls = request.MaximumToolCalls;
        profile.MaximumIterations = request.MaximumIterations;
        profile.ExecutionTimeoutSeconds = request.ExecutionTimeoutSeconds;
        profile.IsEnabled = request.IsEnabled;
        profile.UpdatedAtUtc = DateTime.UtcNow;

        await profileRepository.UpdateAsync(profile, cancellationToken);
        return ToDto(profile);
    }

    public async Task DeleteAsync(
        Guid userId,
        Guid workspaceId,
        Guid profileId,
        CancellationToken cancellationToken)
    {
        await EnsureManagerAsync(userId, workspaceId, cancellationToken);
        var profile = await GetProfileAsync(workspaceId, profileId, cancellationToken);
        await profileRepository.DeleteAsync(profile, cancellationToken);
    }

    private async Task<AgentProfile> GetProfileAsync(
        Guid workspaceId,
        Guid profileId,
        CancellationToken cancellationToken) =>
        await profileRepository.GetAsync(workspaceId, profileId, cancellationToken)
        ?? throw new InvalidOperationException("Agent profile not found in this workspace.");

    private async Task EnsureMemberAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        if (await workspaceRepository.GetMembershipAsync(workspaceId, userId, cancellationToken) is null)
        {
            throw new UnauthorizedAccessException("You are not a member of this workspace.");
        }
    }

    private async Task EnsureManagerAsync(
        Guid userId,
        Guid workspaceId,
        CancellationToken cancellationToken)
    {
        var membership = await workspaceRepository.GetMembershipAsync(
            workspaceId,
            userId,
            cancellationToken);
        if (membership is null ||
            membership.Role is not WorkspaceRole.Owner and not WorkspaceRole.Administrator)
        {
            throw new UnauthorizedAccessException(
                "Only workspace owners and administrators can manage agent profiles.");
        }
    }

    private static void Validate(SaveAgentProfileRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 120 ||
            request.Description.Trim().Length > 500 ||
            string.IsNullOrWhiteSpace(request.Instructions) ||
            request.Instructions.Trim().Length > MaximumInstructionsLength ||
            !(string.Equals(request.ModelProvider.Trim(), "ollama", StringComparison.OrdinalIgnoreCase) ||
              string.Equals(request.ModelProvider.Trim(), "openai-compatible", StringComparison.OrdinalIgnoreCase)) ||
            string.IsNullOrWhiteSpace(request.ModelName) || request.ModelName.Trim().Length > 120 ||
            (request.AllowedToolNames?.Count ?? 0) > 50 ||
            (request.AllowedToolNames ?? []).Any(tool =>
                string.IsNullOrWhiteSpace(tool) || tool.Trim().Length > 120) ||
            (request.AllowedToolNames ?? []).Distinct(StringComparer.Ordinal).Count() !=
                (request.AllowedToolNames?.Count ?? 0) ||
            (request.AllowedKnowledgeSourceIds?.Count ?? 0) > 100 ||
            (request.AllowedKnowledgeSourceIds ?? []).Any(sourceId => sourceId == Guid.Empty) ||
            (request.AllowedKnowledgeSourceIds ?? []).Distinct().Count() !=
                (request.AllowedKnowledgeSourceIds?.Count ?? 0) ||
            !double.IsFinite(request.Temperature) || request.Temperature is < 0 or > 2 ||
            request.MaximumTokens is < 1 or > 8192 ||
            request.MaximumToolCalls is < 0 or > 20 ||
            request.MaximumIterations is < 1 or > 20 ||
            request.ExecutionTimeoutSeconds is < 1 or > 600)
        {
            throw new ArgumentException(
                "Agent profile values are invalid or exceed supported execution limits.");
        }
    }

    private static string[] NormalizeAllowedTools(IReadOnlyList<string>? toolNames) =>
        (toolNames ?? [])
            .Select(tool => tool.Trim())
            .OrderBy(tool => tool, StringComparer.Ordinal)
            .ToArray();

    private static Guid[] NormalizeSourceIds(IReadOnlyList<Guid> sourceIds) =>
        sourceIds.OrderBy(sourceId => sourceId).ToArray();

    private static AgentProfileDto ToDto(AgentProfile profile) =>
        new(
            profile.Id,
            profile.WorkspaceId,
            profile.Name,
            profile.Description,
            profile.Instructions,
            profile.ModelProvider,
            profile.ModelName,
            JsonSerializer.Deserialize<string[]>(profile.AllowedToolNamesJson) ?? [],
            profile.AllowedKnowledgeSourceIdsJson is null
                ? null
                : JsonSerializer.Deserialize<Guid[]>(profile.AllowedKnowledgeSourceIdsJson) ?? [],
            profile.Temperature,
            profile.MaximumTokens,
            profile.MaximumToolCalls,
            profile.MaximumIterations,
            profile.ExecutionTimeoutSeconds,
            profile.IsEnabled,
            profile.CreatedAtUtc,
            profile.UpdatedAtUtc);
}
