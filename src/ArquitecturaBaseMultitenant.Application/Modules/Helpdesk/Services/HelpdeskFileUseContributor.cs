using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>La captura solo se abre enlazada a su pedido. El núcleo repite esta autorización antes de entregar los bytes.</summary>
internal sealed class HelpdeskFileUseContributor(HelpdeskAccessGuard access, IHelpdeskRequestReader reader, ICurrentUser user,
    ITenantContext tenant, IPlatformPermissionService permissions, HelpdeskAvailability installed) : IFileUseContributor, IStoredFileReadPolicy
{
    private static readonly FileUseDefinition Definition = new(HelpdeskCapture.Use,
        HelpdeskCapture.Types.ToDictionary(type => type, _ => (long?)null, StringComparer.Ordinal), CreateImageThumbnail: true)
    { ImageSanitization = ImageSanitization.KeepSize };

    public IReadOnlyList<FileUseDefinition> Uses => [Definition with { ReadPolicy = this }];
    public Error NotFound => HelpdeskRequestErrors.NotFound;
    public StoredFileDelivery DeliveryFor(string verifiedMediaType) => StoredFileDelivery.Inline;

    public async Task<bool> CanReadAsync(StoredFileReadTarget target, CancellationToken ct)
    {
        if (!installed.IsEnabled || target.OwnResourceOnly || user.IntegrationCredentialId is not null) return false;
        if (target.ParentId is { } organization)
        {
            // Solo la bandeja, tras registrar el evento y entrar en el ámbito de la organización del pedido.
            return user.Access == Access.Platform && user.UserId is { } operatorId
                && organization != Guid.Empty && tenant.TenantId == organization
                && await permissions.HasPermissionAsync(operatorId, PlatformPermissions.Helpdesk.Read, ct)
                && await reader.FindCaptureScopeAsync(target.ResourceId, target.FileId, ct) is { } linked
                && linked.Scope.TenantId == organization;
        }

        if (user.Access != Access.Business) return false;
        var member = await access.CheckMemberAsync(ct);
        return member.IsSuccess && await reader.FindCaptureScopeAsync(target.ResourceId, target.FileId, ct, member.Value) is { } request
            && member.Value.Policy.CanRead(request.Scope, request.Participates);
    }
}
