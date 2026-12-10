using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppChatFileUseContributor(ICurrentUser user, ITenantContext tenant, IFeatureService features,
    IPermissionService permissions, IPlatformPermissionService platformPermissions, IWhatsAppChatFileReader links)
    : IFileUseContributor, IStoredFileReadPolicy
{
    public IReadOnlyList<FileUseDefinition> Uses => [WhatsAppChatMediaPolicy.Definition with { ReadPolicy = this }];

    public Error NotFound => WhatsAppErrors.ChatFileNotFound;

    public async Task<bool> CanReadAsync(StoredFileReadTarget target, CancellationToken ct)
    {
        if (user.UserId is not { } viewer || target.ParentId is null) return false;

        return user.Access switch
        {
            Access.Business => await CanReadBusinessAsync(viewer, target, ct),
            Access.Platform => await platformPermissions.HasPermissionAsync(viewer, PlatformPermissions.WhatsApp.Attend, ct)
                && await links.ExistsPlatformLinkAsync(target, ct),
            _ => false,
        };
    }

    private async Task<bool> CanReadBusinessAsync(Guid viewer, StoredFileReadTarget target, CancellationToken ct)
    {
        if (tenant.TenantKind != TenantKind.Business || tenant.TenantId is null
            || !await features.IsEnabledAsync(WhatsAppFeature.Key, ct))
            return false;

        var permission = await links.FindLinkedBusinessInboxAsync(target, ct) switch
        {
            WhatsAppInbox.Customers => Permissions.WhatsApp.Customers,
            WhatsAppInbox.Internal => Permissions.WhatsApp.Internal,
            _ => null,
        };
        return permission is not null && await permissions.HasPermissionAsync(viewer, permission, ct);
    }

    public StoredFileDelivery DeliveryFor(string verifiedMediaType) => WhatsAppChatMediaPolicy.Find(verifiedMediaType)?.Kind switch
    {
        WhatsAppMediaKind.Image => StoredFileDelivery.Inline,
        WhatsAppMediaKind.Audio or WhatsAppMediaKind.Video => StoredFileDelivery.InlineWithRanges,
        _ => StoredFileDelivery.Attachment,
    };
}
