using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppChatFileReadService(ICurrentUser user, ITenantContext tenant, IWhatsAppChatFileReader links,
    IStoredFileService storedFiles, TimeProvider clock, ILogger<WhatsAppChatFileReadService> logger) : IWhatsAppChatFileReadService
{
    public Task<Result<StoredFileResponse>> OpenAsync(WhatsAppInbox? inbox, Guid chatId, Guid fileId, StoredFileVariant variant,
        CancellationToken ct) => OperationLog.RunQuietAsync<StoredFileResponse>(logger, clock, "OpenWhatsAppChatFile", async () =>
    {
        var platform = inbox is null;
        if (user.UserId is null || user.Access != (platform ? Access.Platform : Access.Business)
            || (!platform && (tenant.TenantKind != TenantKind.Business || tenant.TenantId is null))
            || await links.FindChannelAsync(inbox, chatId, ct) is not { } channelId)
            return WhatsAppErrors.ChatFileNotFound;

        return await storedFiles.OpenAsync(WhatsAppChatMediaPolicy.Use, new StoredFileReadTarget(fileId, chatId, channelId), variant, ct);
    });
}
