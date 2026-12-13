using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// El trabajo del turno de cada organización para bajar los archivos de su chat (ADR 0080): reclama de a un vínculo vencido,
/// lo baja fuera de la transacción y lo confirma solo si sigue pendiente en el alcance del turno. Las esperas de los
/// reintentos viven en la fila; las decide el turno común con las que declara <c>whatsapp.download-chat-media</c>.
/// </summary>
internal sealed class WhatsAppChatFileService(IWhatsAppChatFileRepository links, WhatsAppChatMediaResolver resolver,
    IWhatsAppMediaClient media, IFileIntake intake, IWhatsAppModuleState module, WhatsAppChatMediaWriter writer,
    IOrganizationTurnQueue turns, ITenantContext tenant, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<WhatsAppChatFileService> logger)
    : IWhatsAppChatFileService
{
    public Task<OrganizationTurnItem?> ClaimNextDueAsync(DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken ct) =>
        OperationLog.RunQuietValueAsync(logger, clock, "ClaimWhatsAppChatMedia", async () =>
        {
            if (!OwnsScope()) return null;
            var claimed = await unitOfWork.ExecuteInTransactionAsync(async c =>
                Result.Success(await links.ClaimNextDueAsync(nowUtc, claimedUntilUtc, c)), CommitPolicy.OnSuccess, ct);
            return claimed.Value;
        });

    public Task<OrganizationTurnItemOutcome> ProcessAsync(DownloadChatMedia turn, OrganizationTurnItem item, CancellationToken ct) =>
        OperationLog.RunQuietValueAsync(logger, clock, "DownloadWhatsAppChatMedia", () => DownloadAsync(turn, item, ct));

    public Task RecordRetryAsync(DownloadChatMedia turn, OrganizationTurnItem item, DateTime? nextAttemptAtUtc, CancellationToken ct) =>
        OperationLog.RunQuietAsync(logger, clock, "RetryWhatsAppChatMedia", () => unitOfWork.ExecuteInTransactionAsync(async c =>
        {
            if (!Owns(turn)) return Result.Success();
            if (nextAttemptAtUtc is { } nextAtUtc) await writer.ScheduleRetryAsync(item.Id, nextAtUtc, c);
            else await writer.RecordAsync(item.Id, turn.TenantId, WhatsAppChatFileLinkState.Failed, null, null, c);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct));

    public async Task<TimeSpan?> RequeueIfPendingAsync(DownloadChatMedia turn, CancellationToken ct)
    {
        TimeSpan? delay = null;
        var (_, sent) = await SendTurnAsync("RequeueWhatsAppChatMediaTurn", async c =>
        {
            if (!Owns(turn) || await links.FindNextDueAtUtcAsync(c) is not { } dueAtUtc) return null;

            var wait = dueAtUtc - clock.GetUtcNow().UtcDateTime;
            delay = wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
            return await turns.TrySendAsync(id => turn with { TurnId = id }, delay.Value, c);
        }, ct);
        return sent ? delay : null;
    }

    public async Task<Result> ResumeTurnAsync(CancellationToken ct)
    {
        var (result, _) = await SendTurnAsync("ResumeWhatsAppChatMediaTurn", c => OwnsScope()
            ? turns.TrySendAsync(id => new DownloadChatMedia(tenant.TenantId, id), TimeSpan.Zero, c)
            : Task.FromResult<DownloadChatMedia?>(null), ct);
        return result;
    }

    /// <summary>
    /// Encola el turno que arma <paramref name="send"/> en su propia transacción; si no se confirma, suelta la marca que tomó
    /// para que el rescate no espere a que venza. Sent dice si el turno quedó en la cola.
    /// </summary>
    private async Task<(Result Result, bool Sent)> SendTurnAsync(string operation, Func<CancellationToken, Task<DownloadChatMedia?>> send,
        CancellationToken ct)
    {
        DownloadChatMedia? sent = null;
        var committed = false;
        try
        {
            var result = await OperationLog.RunAsync(logger, clock, operation, () => unitOfWork.ExecuteInTransactionAsync(async c =>
            {
                sent = await send(c);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));
            committed = result.IsSuccess;
            return (result, committed && sent is not null);
        }
        finally
        {
            if (!committed && sent is not null) await turns.ReleaseAsync(sent, CancellationToken.None);
        }
    }

    private async Task<OrganizationTurnItemOutcome> DownloadAsync(DownloadChatMedia turn, OrganizationTurnItem item, CancellationToken ct)
    {
        if (!Owns(turn)) return OrganizationTurnItemOutcome.Done;

        var source = await links.FindMediaAsync(item.Id, ct);
        if (source is null) return OrganizationTurnItemOutcome.Done;
        if (turn.TenantId is { } organizationId && !await module.IsEnabledAsync(organizationId, ct))
            return OrganizationTurnItemOutcome.RetryLater;

        var credentials = await resolver.FindAsync(turn.TenantId, source.ChannelId, ct);
        if (credentials is not { } channel)
        {
            await RecordAsync(turn, item, WhatsAppChatFileLinkState.Failed, source.MediaId, null, ct);
            return OrganizationTurnItemOutcome.Done;
        }

        var downloaded = await media.DownloadAsync(source.MediaId, channel.PhoneNumberId, channel.Token,
            (content, c) => IntakeAsync(source, content, c), ct);
        if (downloaded.Outcome == WhatsAppMediaOutcome.Unavailable) return OrganizationTurnItemOutcome.RetryLater;

        var file = downloaded.Value?.File;
        var state = downloaded.Value?.Rejection switch
        {
            _ when file is not null => WhatsAppChatFileLinkState.Stored,
            FileIntakeRejection.TooLarge or FileIntakeRejection.UnsupportedType => WhatsAppChatFileLinkState.Skipped,
            _ => WhatsAppChatFileLinkState.Failed,
        };
        // Si el commit falla, el diario reconcilia los bytes. Solo se descarta aquí si sabemos que nadie los vinculó.
        var recorded = await RecordAsync(turn, item, state, source.MediaId, file, ct);
        if (!recorded && file is not null) await intake.DiscardAsync(file, ct);
        return OrganizationTurnItemOutcome.Done;
    }

    private async Task<FileIntakeResult> IntakeAsync(WhatsAppChatMediaSource source, WhatsAppMediaDownload content, CancellationToken ct)
    {
        var mediaType = WhatsAppChatMediaPolicy.Normalize(content.MediaType);
        if (mediaType is null || WhatsAppChatMediaPolicy.Find(mediaType) is not { } allowed
            || !string.Equals(WhatsAppChatMediaPolicy.Normalize(source.MediaType), mediaType, StringComparison.OrdinalIgnoreCase))
            return FileIntakeResult.Rejected(FileIntakeRejection.UnsupportedType);

        var digest = FileSha256.Decode(content.Sha256);
        if (content.Id != source.MediaId || digest is null
            || source.Sha256 is { } expected && (FileSha256.Decode(expected) is not { } declared
                || !CryptographicOperations.FixedTimeEquals(declared, digest)))
            return FileIntakeResult.Rejected(FileIntakeRejection.HashMismatch);

        var declaredFile = new DeclaredFile(source.DeclaredFileName ?? string.Empty, mediaType, content.ByteLength, content.Sha256)
        {
            PreservePdfForPrivateDocumentReview = tenant.TenantKind == TenantKind.Business && mediaType == FileMediaTypes.Pdf
                && await module.IsDocumentReviewEnabledAsync(tenant.RequiredTenantId, ct),
        };
        return await intake.IntakeAsync(WhatsAppChatMediaPolicy.Use, content.Content, declaredFile, allowed.Limit, ct);
    }

    private bool OwnsScope() => tenant.TenantKind != TenantKind.Personal;

    private bool Owns(DownloadChatMedia turn) => tenant.TenantId == turn.TenantId && OwnsScope();

    private async Task<bool> RecordAsync(DownloadChatMedia turn, OrganizationTurnItem item, WhatsAppChatFileLinkState state,
        string? mediaId, VerifiedFile? file, CancellationToken ct)
    {
        var result = await unitOfWork.ExecuteInTransactionAsync(async c =>
            Result.Success(await writer.RecordAsync(item.Id, turn.TenantId, state, mediaId, file, c)), CommitPolicy.OnSuccess, ct);
        return result.Value;
    }
}
