using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

internal interface IWhatsAppTemplateOperationService
{
    Task<Result<Guid?>> RequestAsync(WhatsAppTemplateAccountRow account, WhatsAppTemplateRow template, CancellationToken ct);
    Task<Result<WhatsAppTemplateOperation?>> BeginAsync(WhatsAppTemplateAccountRow account, Guid operationId, CancellationToken ct);
    Task<Result<bool>> ConfirmAsync(WhatsAppTemplateAccountRow account, Guid operationId, WhatsAppTemplateOperation operation, CancellationToken ct);
    Task<Result> FinishAsync(WhatsAppTemplateAccountRow account, Guid operationId, WhatsAppMetaTemplate? issued,
        string? reviewReason, bool retry, CancellationToken ct);
    Task<Result> ReconnectAsync(WhatsAppTemplateAccountRow account, CancellationToken ct);
}

internal sealed record WhatsAppTemplateOperation(Guid TemplateId, string MetaName, string MetaLanguage, string? DeleteId,
    WhatsAppTemplateSubmission? Submission, bool Interrupted, uint? Version);
