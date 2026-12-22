using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// La retención de WhatsApp. La copia global de la entrada (<c>identity.WhatsAppMessages</c>) vence a los 90 días fijos desde
/// que llegó: es técnica y además se purga al pasar a la organización. Se borra solo lo terminado; lo que la cola todavía tiene
/// que procesar (pendiente, pospuesto, con lease o con reintento) conserva la fila y el contenido, incluso si agotó los intentos. Los chats vencen con el plazo de su dueño (272): el de la
/// organización del alcance, recortado a su tope (ADR 0069 §4: el menor de los dos, sin tocar lo guardado), o el del número de
/// Plataforma, que no tiene tope. Un mensaje vencido queda como
/// hecho sin contenido; la vista previa y la copia vinculada vencen con él. Cada llamada es un lote en su transacción, y repetirla
/// no cambia lo ya borrado.
/// </summary>
internal sealed class WhatsAppMessageRetentionService(IWhatsAppMessageRepository messages, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<WhatsAppMessageRetentionService> logger, IWhatsAppCodeQuotaRepository quotas,
    IWhatsAppChatRetentionRepository chats, WhatsAppSettingsResolver settings,
    WhatsAppOutboxRetentionWriter retentionWriter, WhatsAppChatMediaWriter attachments) : IWhatsAppMessageRetentionService
{
    internal const int RetentionDays = 90;
    internal const int BatchSize = 100;

    public Task<Result<WhatsAppExpiredMessagesPlan>> PlanExpiredMessagesAsync(IReadOnlyCollection<Guid> excludedIds, CancellationToken ct) =>
        OperationLog.RunAsync<WhatsAppExpiredMessagesPlan>(logger, clock, "PlanRetainWhatsAppMessages", async () =>
        {
            var beforeUtc = clock.GetUtcNow().UtcDateTime.AddDays(-RetentionDays);
            var expired = await messages.ListExpiredAsync(beforeUtc, BatchSize, excludedIds, ct);
            if (expired.Count == 0) return new WhatsAppExpiredMessagesPlan([], [], await messages.HasProtectedExpiredAsync(beforeUtc, ct));
            var organizations = await retentionWriter.ResolveOrganizationsFromMessagesAsync(expired, ct);
            return new WhatsAppExpiredMessagesPlan([.. expired.Select(row => row.Id)], organizations);
        });

    public Task<Result> ConsolidateOrganizationMessagesAsync(IReadOnlyCollection<Guid> outboxMessageIds, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ConsolidateRetainWhatsAppOrganizationMessages", async () =>
        {
            if (outboxMessageIds.Count == 0) return Result.Success();
            return await unitOfWork.ExecuteInTransactionAsync(async c =>
            {
                await retentionWriter.ConsolidateOrganizationFromMessagesAsync(outboxMessageIds, c);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });

    public Task<Result<IReadOnlyList<Guid>>> PurgeExpiredMessagesAsync(IReadOnlyCollection<Guid> candidateIds, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RetainWhatsAppMessages", async () =>
        {
            if (candidateIds.Count == 0) return Result.Success<IReadOnlyList<Guid>>([]);
            var beforeUtc = clock.GetUtcNow().UtcDateTime.AddDays(-RetentionDays);
            return await unitOfWork.ExecuteInTransactionAsync(async c =>
            {
                var locked = await messages.LockExpiredByIdsAsync(candidateIds, beforeUtc, c);
                if (locked.Count == 0) return Result.Success<IReadOnlyList<Guid>>([]);
                Guid[] outboxIds = [.. locked.Where(row => row.OutboxMessageId is not null).Select(row => row.OutboxMessageId!.Value).Distinct()];
                await retentionWriter.ConsolidatePlatformFromMessagesAsync(outboxIds, c);
                Guid[] purged = [.. locked.Select(row => row.Id)];
                await messages.DeleteByIdsAsync(purged, c);
                return Result.Success<IReadOnlyList<Guid>>(purged);
            }, CommitPolicy.OnSuccess, ct);
        });

    public Task<Result<int>> ClearExpiredTextsAsync(CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RetainWhatsAppMessageTexts", () => unitOfWork.ExecuteInTransactionAsync(async c =>
        {
            var cleared = await messages.ClearExpiredTextAsync(clock.GetUtcNow().UtcDateTime.AddDays(-RetentionDays), BatchSize, c);
            return Result.Success(cleared);
        }, CommitPolicy.OnSuccess, ct));

    public Task<Result<int>> PurgeExpiredQuotaIpsAsync(CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RetainWhatsAppQuotaIps", () => unitOfWork.ExecuteInTransactionAsync(async c =>
        {
            var expiredIps = await quotas.ListExpiredIpsAsync(DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime), BatchSize, c);
            foreach (var ip in expiredIps) quotas.Remove(ip);
            return Result.Success(expiredIps.Count);
        }, CommitPolicy.OnSuccess, ct));

    public Task<Result<int>> ClearExpiredOrganizationChatsAsync(CancellationToken ct, WhatsAppPrefillProgress? progress = null) =>
        OperationLog.RunAsync(logger, clock, "RetainWhatsAppOrganizationChats", () => unitOfWork.ExecuteInTransactionAsync(async c =>
        {
            var beforeUtc = await settings.CutoffUtcAsync(false, clock.GetUtcNow().UtcDateTime, c);
            var expired = await chats.ListExpiredMessagesAsync(beforeUtc, BatchSize, c);
            foreach (var message in expired) message.ClearRetainedContent();
            var actions = await chats.ListExpiredAssistantContentAsync(beforeUtc, BatchSize, c);
            foreach (var action in actions) action.ClearRetainedContent();
            var previews = await chats.ListExpiredPreviewsAsync(beforeUtc, BatchSize, c);
            foreach (var chat in previews) chat.ClearPreview();
            var links = await chats.ListExpiredLinkPreviewsAsync(beforeUtc, BatchSize, c);
            foreach (var link in links) link.ClearPreview();
            var copies = await chats.ListExpiredLinkedMessagesAsync(beforeUtc, BatchSize, c);
            foreach (var copy in copies) copy.ClearText();
            var removedFiles = await attachments.PurgeExpiredAsync(beforeUtc, BatchSize, c);
            var removedModeChanges = await chats.PurgeExpiredModeChangesAsync(beforeUtc, BatchSize, c);
            var clearedPrefills = await chats.ClearExpiredPrefillsAsync(beforeUtc, BatchSize, c, progress);
            return Result.Success(expired.Count + actions.Count + previews.Count + links.Count + copies.Count + removedFiles + removedModeChanges + clearedPrefills);
        }, CommitPolicy.OnSuccess, ct));

    public Task<Result<int>> ClearExpiredPlatformChatsAsync(CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "RetainPlatformWhatsAppChats", () => unitOfWork.ExecuteInTransactionAsync(async c =>
        {
            var beforeUtc = await settings.CutoffUtcAsync(true, clock.GetUtcNow().UtcDateTime, c);
            var expired = await chats.ListExpiredPlatformMessagesAsync(beforeUtc, BatchSize, c);
            foreach (var message in expired) message.ClearContent();
            var previews = await chats.ListExpiredPlatformPreviewsAsync(beforeUtc, BatchSize, c);
            foreach (var chat in previews) chat.ClearPreview();
            var removedFiles = await attachments.PurgeExpiredAsync(beforeUtc, BatchSize, c);
            return Result.Success(expired.Count + previews.Count + removedFiles);
        }, CommitPolicy.OnSuccess, ct));
}
