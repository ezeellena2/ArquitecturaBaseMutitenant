using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAgentCreationIdempotencyContributor(WhatsAppAgentDetailResolver agents, ICurrentUser actor,
    IFeatureService features, IPermissionService permissions, ITenantContext tenant) : IDurableIdempotencyContributor
{
    public string Kind => IConversationAgentCreationService.ReferenceKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        if (!await features.IsEnabledAsync(WhatsAppFeature.Key, ct) || !await features.IsEnabledAsync("assistant", ct))
            return ConversationAgentErrors.NotFound;
        if (actor.Access != Access.Business || !await CanReadAsync(ct)) return AccessErrors.Wrong;

        var agent = await agents.ReadAsync(targetId, ct);
        return agent.IsFailure ? agent.Error : WhatsAppAgentDetailResolver.Created(agent.Value);
    }

    private async Task<bool> CanReadAsync(CancellationToken ct)
    {
        if (actor.IntegrationCredentialId is not { } credential)
            return actor.UserId is { } userId && await permissions.HasPermissionAsync(userId, Permissions.WhatsApp.Manage, ct);
        if (tenant.TenantKind != TenantKind.Business || tenant.TenantId is not { } organization) return false;
        var grants = await permissions.GetIntegrationPermissionsAsync(credential, ct);
        return grants.TenantId == organization && grants.Assigned.Contains(Permissions.WhatsApp.Manage, StringComparer.Ordinal);
    }
}
