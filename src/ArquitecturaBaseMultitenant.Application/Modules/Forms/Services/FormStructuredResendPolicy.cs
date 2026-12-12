using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Comprueba funcionalidad y acceso del destinatario de la organización para un reenvío de fondo.</summary>
internal sealed class FormStructuredResendPolicy(
    ITenantContext tenant,
    IPlatformTenantFeatureAvailability features,
    IUserStatusReader users,
    IRoleReader roles)
{
    internal Task<bool> IsAvailableAsync(CancellationToken ct) =>
        tenant.TenantId is { } tenantId ? features.IsBusinessModuleEnabledAsync(tenantId, "forms", ct) : Task.FromResult(false);

    internal async Task<bool> CanRecipientAnswerAsync(StructuredRecipient recipient, CancellationToken ct)
    {
        if (!await IsAvailableAsync(ct)) return false;

        if (recipient.Kind == StructuredRecipientKind.Contact)
            return recipient.ContactId is { } contactId && contactId != Guid.Empty;

        if (recipient.Kind != StructuredRecipientKind.Member || recipient.UserId is not { } userId || userId == Guid.Empty
            || await users.GetStatusAsync(userId, ct) != UserStatus.Active)
            return false;

        var roleIds = await roles.ListOrganizationRoleIdsAsync(userId, ct);
        var grants = await roles.ListPermissionsByRoleAsync(roleIds, ct);
        return Permissions.Inclusions.Effective(grants.Values.SelectMany(permissions => permissions))
            .Contains(Permissions.Forms.RecordsCreate, StringComparer.Ordinal);
    }
}
