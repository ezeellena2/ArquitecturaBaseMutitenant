using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppFormActionMirrorService(ITenantContext current, ITenantReader tenants, ITenantScope scope,
    IUnitOfWork unitOfWork, IWhatsAppFormActionReader records, WhatsAppConversationLinkWriter links,
    TimeProvider clock, ILogger<WhatsAppFormActionMirrorService> logger) : IWhatsAppFormActionMirrorService
{
    public Task<Result> ConsumeAsync(CopyWhatsAppFormActionNotice message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "CopyWhatsAppFormActionNotice", () => CopyAsync(message, ct));

    private async Task<Result> CopyAsync(CopyWhatsAppFormActionNotice command, CancellationToken ct)
    {
        if (command.TenantId is not { } organization || current.TenantId != organization
            || await tenants.FindByIdAsync(organization, ct) is not { Kind: TenantKind.Business, Status: TenantStatus.Active })
            return Result.Success();

        using var shared = scope.Enter(organization, TenantKind.Business);
        return await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var message = await records.FindNoticeAsync(command.MessageId, token);
            if (message is { LocationAccountId: null }) await links.CopyNoticeAsync(message, records, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
    }
}
