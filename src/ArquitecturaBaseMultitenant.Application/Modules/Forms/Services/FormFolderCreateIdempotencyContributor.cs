using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Recibo idempotente para altas de carpeta invocadas por credenciales MCP (E26, B6).</summary>
internal sealed class FormFolderCreateIdempotencyContributor(
    ICurrentUser actor,
    IFeatureService features,
    IPermissionService permissions,
    IFormFolderReader reader) : IDurableIdempotencyContributor
{
    public string Kind => FormFolderWriteReceipts.ReferenceKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken ct)
    {
        if (!await features.IsEnabledAsync("forms", ct)) return FormFolderErrors.NotFound;
        if (actor.Access != Access.Business) return AccessErrors.Wrong;

        var allowed = actor.IntegrationCredentialId is { } credentialId
            ? (await permissions.GetIntegrationPermissionsAsync(credentialId, ct)).Assigned.Contains(Permissions.Forms.Manage, StringComparer.Ordinal)
            : actor.UserId is { } userId && await permissions.HasPermissionAsync(userId, Permissions.Forms.Manage, ct);
        if (!allowed) return AccessErrors.Wrong;

        var all = await reader.ListAllMetaAsync(ct);
        var folder = all.SingleOrDefault(item => item.Id == targetId);
        if (folder is null) return FormFolderErrors.NotFound;

        return FormFolderWriteReceipts.Created(new FormFolderCreatedResponse(
            folder.Id, folder.ParentFolderId, folder.Name, folder.Icon, folder.SystemKey, folder.Version));
    }
}
