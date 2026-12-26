using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Los pasos de crear o borrar una plantilla en Meta, cada uno en su transacción: la llamada va en el medio, y si se corta queda anotado dónde
/// seguir.
/// </summary>
internal sealed class WhatsAppTemplateOperationService(WhatsAppTemplateOperationWriter writer, IWhatsAppTemplateReader templates,
    IWhatsAppTemplateStateRepository states, WhatsAppChannelUsageWriter usage, IWhatsAppChannelCache cache, ITenantContext tenant,
    IUnitOfWork unitOfWork, TimeProvider clock, ILogger<WhatsAppTemplateOperationService> logger) : IWhatsAppTemplateOperationService
{
    public Task<Result<Guid?>> RequestAsync(WhatsAppTemplateAccountRow account, WhatsAppTemplateRow template, CancellationToken ct) =>
        OperationLog.RunAsync<Guid?>(logger, clock, "WhatsAppTemplateRequest", () =>
            unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                var current = await templates.FindAsync(tenant.TenantId is null, template.Id, token);
                if (current?.Version != template.Version) return Result.Success<Guid?>(null);
                return Result.Success(await writer.RequestAsync(account, template.Id, template.MetaName, template.MetaLanguage,
                    template.Category, null, token));
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result<WhatsAppTemplateOperation?>> BeginAsync(WhatsAppTemplateAccountRow account, Guid operationId, CancellationToken ct) =>
        OperationLog.RunAsync<WhatsAppTemplateOperation?>(logger, clock, "WhatsAppTemplateBegin", () =>
            unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                var skip = Result.Success<WhatsAppTemplateOperation?>(null);
                var row = await writer.LockAsync(account, operationId, token);
                var now = clock.GetUtcNow().UtcDateTime;
                if (row?.SourceTemplateId is not { } id || !await writer.CurrentAsync(account, token)) return skip;
                if (await DeferIfBusyAsync(account, row, now, token)) return skip;
                var platform = tenant.TenantId is null;
                var template = await templates.FindAsync(platform, id, token);
                if (writer.Reserved(row.MetaName) || (row.RemovalRequestedAtUtc.HasValue
                    ? row.MetaTemplateId is null || await templates.NameTakenAsync(platform, row.MetaName, token)
                    : template?.MetaName != row.MetaName || template.MetaLanguage != row.MetaLanguage
                        || row.SourceVersion.HasValue && row.SourceVersion != template.Version))
                {
                    row.RequireReview("identity_changed", now);
                    return skip;
                }
                var operation = new WhatsAppTemplateOperation(id, row.MetaName, row.MetaLanguage,
                    row.RemovalRequestedAtUtc.HasValue ? row.MetaTemplateId : null, template is null ? null : WhatsAppTemplateIssuer.Submission(template),
                    row.SubmittedAtUtc.HasValue, template?.Version);
                row.MoveToChannel(account.ChannelId);
                row.Begin(now);
                return Result.Success<WhatsAppTemplateOperation?>(operation);
            }, CommitPolicy.OnSuccess, ct));

    // La conciliación puede tardar varias páginas. Antes del efecto se valida otra vez la generación bajo el lock.
    public Task<Result<bool>> ConfirmAsync(WhatsAppTemplateAccountRow account, Guid operationId, WhatsAppTemplateOperation operation,
        CancellationToken ct) =>
        OperationLog.RunAsync<bool>(logger, clock, "WhatsAppTemplateConfirm", () =>
            unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                var row = await writer.LockHeldAsync(account, operationId, token);
                if (row is null || row.SourceTemplateId != operation.TemplateId) return Result.Success(false);
                var now = clock.GetUtcNow().UtcDateTime;
                var platform = tenant.TenantId is null;
                if (!await writer.CurrentAsync(account, token))
                {
                    // Todavía no se le pidió nada a Meta: la retoma enseguida otro número de la cuenta.
                    if (await writer.PassOnAsync(account, row, token) is { } next)
                    {
                        row.Release();
                        await writer.ScheduleAsync(next, row, TimeSpan.Zero, token);
                    }
                    else row.RequireReview("identity_changed", now);
                    return Result.Success(false);
                }
                if (writer.Reserved(row.MetaName)
                    || row.MetaTemplateId != operation.DeleteId
                    || (row.RemovalRequestedAtUtc.HasValue ? await templates.NameTakenAsync(platform, row.MetaName, token)
                        : (await templates.FindAsync(platform, operation.TemplateId, token))?.Version != operation.Version))
                {
                    row.RequireReview("identity_changed", now);
                    return Result.Success(false);
                }
                if (operation.Version is { } version) row.ConfirmSubmission(version, now);
                return Result.Success(true);
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result> FinishAsync(WhatsAppTemplateAccountRow account, Guid operationId, WhatsAppMetaTemplate? issued,
        string? reviewReason, bool retry, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "WhatsAppTemplateFinish", () =>
            unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                // Lo que Meta confirmó vale aunque mientras tanto la haya tomado otro número de la cuenta: la operación es una sola. Una
                // falla cuenta solo si este sigue a cargo, y rendirse le puede tocar a cualquiera.
                var confirmed = reviewReason is null && !retry;
                var row = confirmed || reviewReason == "retries_exhausted" ? await writer.LockAsync(account, operationId, token)
                    : await writer.LockHeldAsync(account, operationId, token);
                if (row is null) return Result.Success();
                var now = clock.GetUtcNow().UtcDateTime;
                if (row.SourceChannelId == account.ChannelId && !await writer.CurrentAsync(account, token)
                    && await writer.PassOnAsync(account, row, token) is null)
                    row.RequireReview("connection_changed", now);
                else if (reviewReason == "retries_exhausted" && await DeferIfBusyAsync(account, row, now, token)) return Result.Success();
                else if (reviewReason is not null)
                {
                    if (issued is not null && issued.MetaName == row.MetaName && issued.MetaLanguage == row.MetaLanguage)
                        row.Apply(issued.MetaTemplateId, issued.Status, issued.Category, issued.RejectionReason, now);
                    row.RequireReview(reviewReason, now);
                }
                else if (retry) row.Release();
                else await RecordConfirmedAsync(row, issued, now, token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));

    /// <summary>Guarda lo que Meta confirmó: la retirada se borra y la creada queda emitida, si nadie las cambió en el medio.</summary>
    private async Task RecordConfirmedAsync(WhatsAppTemplateState row, WhatsAppMetaTemplate? issued, DateTime nowUtc, CancellationToken ct)
    {
        var platform = tenant.TenantId is null;
        if (row.RemovalRequestedAtUtc.HasValue)
        {
            if (await templates.NameTakenAsync(platform, row.MetaName, ct)) row.RequireReview("identity_changed", nowUtc);
            else states.Remove(row);
        }
        else if (row.SourceTemplateId is not { } templateId
            || (await templates.FindAsync(platform, templateId, ct))?.Version != row.SourceVersion
            || issued?.MetaTemplateId is null || issued.MetaName != row.MetaName || issued.MetaLanguage != row.MetaLanguage
            || row.MetaTemplateId is not null && row.MetaTemplateId != issued.MetaTemplateId)
            row.RequireReview("identity_changed", nowUtc);
        else row.RecordIssued(issued.MetaTemplateId, issued.Status, issued.Category, issued.RejectionReason, nowUtc, issued.HeaderFormat);
    }

    private async Task<bool> DeferIfBusyAsync(WhatsAppTemplateAccountRow account, WhatsAppTemplateState row, DateTime nowUtc, CancellationToken ct)
    {
        if (row.StartedAtUtc is not { } started || started + WhatsAppTemplateOperationWriter.RecoveryDelay <= nowUtc) return false;
        await writer.ScheduleAsync(account, row, started + WhatsAppTemplateOperationWriter.RecoveryDelay - nowUtc, ct);
        return true;
    }

    public Task<Result> ReconnectAsync(WhatsAppTemplateAccountRow account, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "WhatsAppTemplateReconnect", async () =>
        {
            var saved = await unitOfWork.ExecuteInTransactionAsync(async token => Result.Success(
                await usage.MarkReconnectRequiredChannelAsync(account.WabaId, account.ChannelId, account.EncryptedToken, token)),
                CommitPolicy.OnSuccess, ct);
            if (saved is { IsSuccess: true, Value: true }) await cache.RefreshAsync(ct);
            return saved.IsFailure ? Result.Failure(saved.Error) : Result.Success();
        });
}
