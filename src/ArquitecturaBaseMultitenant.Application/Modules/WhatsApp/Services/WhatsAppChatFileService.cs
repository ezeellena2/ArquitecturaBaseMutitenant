using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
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

/// <summary>Descarga fuera de la transacción y confirma el archivo solo si el vínculo sigue pendiente en el alcance del trabajo.</summary>
internal sealed class WhatsAppChatFileService(IWhatsAppChatFileRepository links, WhatsAppChatMediaResolver resolver,
    IWhatsAppMediaClient media, IFileIntake intake, IExclusiveSlots slots, IWhatsAppModuleState module, WhatsAppChatMediaWriter writer,
    ITenantContext tenant, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<WhatsAppChatFileService> logger) : IWhatsAppChatFileService
{
    public Task<Result> ConsumeAsync(DownloadChatMedia message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "DownloadWhatsAppChatMedia", () => DownloadAsync(message, ct));

    public Task GiveUpAsync(DownloadChatMedia message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "GiveUpWhatsAppChatMedia", async () =>
        {
            if (OwnsMessage(message)) await RecordAsync(message, WhatsAppChatFileLinkState.Failed, null, null, ct);
            return Result.Success();
        });

    private async Task<Result> DownloadAsync(DownloadChatMedia message, CancellationToken ct)
    {
        if (!OwnsMessage(message)) return Result.Success();

        await using var slot = await slots.TryTakeAsync("whatsapp-chat-media", message.MessageId, ct);
        if (slot is null) return Result.Success();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct, slot.LeaseLost);

        var source = await links.FindMediaAsync(message.ChatId, message.MessageId, budget.Token);
        if (source is null) return Result.Success();
        if (message.TenantId is { } organizationId && !await module.IsEnabledAsync(organizationId, budget.Token))
            return await RetryAsync(message, source, budget.Token);

        var credentials = await resolver.FindAsync(message.TenantId, source.ChannelId, budget.Token);
        if (credentials is not { } channel)
        {
            await RecordAsync(message, WhatsAppChatFileLinkState.Failed, source.MediaId, null, budget.Token);
            return Result.Success();
        }

        var downloaded = await media.DownloadAsync(source.MediaId, channel.PhoneNumberId, channel.Token,
            (content, c) => IntakeAsync(source, content, c), budget.Token);
        if (downloaded.Outcome == WhatsAppMediaOutcome.Unavailable)
            return await RetryAsync(message, source, budget.Token);

        var file = downloaded.Value?.File;
        var state = downloaded.Value?.Rejection switch
        {
            _ when file is not null => WhatsAppChatFileLinkState.Stored,
            FileIntakeRejection.TooLarge or FileIntakeRejection.UnsupportedType => WhatsAppChatFileLinkState.Skipped,
            _ => WhatsAppChatFileLinkState.Failed,
        };
        // Si el commit falla, el diario reconcilia los bytes. Solo se descarta aquí si sabemos que nadie los vinculó.
        var recorded = await RecordAsync(message, state, source.MediaId, file, budget.Token);
        if (!recorded && file is not null) await intake.DiscardAsync(file, ct);
        return Result.Success();
    }

    private async Task<Result> RetryAsync(DownloadChatMedia message, WhatsAppChatMediaSource source, CancellationToken ct)
    {
        if (await RecordAsync(message, WhatsAppChatFileLinkState.Retrying, source.MediaId, null, ct))
            throw new HttpRequestException("WhatsApp chat media is temporarily unavailable.");
        return Result.Success();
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

    private bool OwnsMessage(DownloadChatMedia message) =>
        tenant.TenantId == message.TenantId && tenant.TenantKind != TenantKind.Personal;

    private async Task<bool> RecordAsync(DownloadChatMedia message, WhatsAppChatFileLinkState state,
        string? mediaId, VerifiedFile? file, CancellationToken ct)
    {
        var result = await unitOfWork.ExecuteInTransactionAsync(async c =>
            Result.Success(await writer.RecordAsync(message, state, mediaId, file, c)), CommitPolicy.OnSuccess, ct);
        return result.Value;
    }
}
