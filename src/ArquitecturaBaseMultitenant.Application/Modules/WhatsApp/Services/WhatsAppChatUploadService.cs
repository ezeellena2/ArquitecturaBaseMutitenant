using System.Net.Mime;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Verifica y almacena los bytes antes de abrir la transacción que vincula el archivo al envío.</summary>
internal sealed partial class WhatsAppChatUploadService(IFileIntake intake, IWhatsAppChatUploadReader chats,
    WhatsAppConversationEditor editor, StoredFileWriter storedFiles, IWhatsAppChatFileRepository links,
    IDurableIdempotencyWriter idempotency, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<WhatsAppChatUploadService> logger)
    : IWhatsAppChatUploadService
{
    public Task<Result<IdempotentReplayResponse<WhatsAppChatAttachmentAcceptedResponse>>> SendAsync(WhatsAppInbox? inbox, Guid id,
        SendWhatsAppAttachmentRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<IdempotentReplayResponse<WhatsAppChatAttachmentAcceptedResponse>>(logger, clock, "SendWhatsAppChatFile", async () =>
        {
            if (request.Content is null || string.IsNullOrWhiteSpace(request.FileName) || request.ByteLength == 0)
                return FieldErrors.Validation("file", WhatsAppTexts.Get("WhatsApp.Validation.Required"));
            if (request.Text?.Length > WhatsAppTextLimits.ChatFileCaption)
                return FieldErrors.Validation("text", WhatsAppTexts.Get("WhatsApp.Validation.TooLong"));
            var mediaType = WhatsAppChatMediaPolicy.Normalize(request.MediaType);
            var declaredPolicy = WhatsAppChatMediaPolicy.Find(mediaType);
            if (declaredPolicy is null && !string.IsNullOrWhiteSpace(request.MediaType)
                && !string.Equals(mediaType, MediaTypeNames.Application.Octet, StringComparison.OrdinalIgnoreCase))
                return WhatsAppErrors.ChatFileUnsupported;
            var uploadLimit = declaredPolicy?.Limit ?? WhatsAppChatMediaPolicy.MaxBytes;
            if (request.ByteLength > uploadLimit) return WhatsAppErrors.ChatFileTooLarge(uploadLimit);
            if (!await chats.ExistsAsync(inbox, id, ct)) return WhatsAppErrors.ConversationNotFound;

            var received = await intake.IntakeAsync(WhatsAppChatMediaPolicy.Use, request.Content,
                new DeclaredFile(request.FileName, mediaType, request.ByteLength), uploadLimit, ct);
            if (received.File is not { } file)
                return received.Rejection == FileIntakeRejection.TooLarge
                    ? WhatsAppErrors.ChatFileTooLarge(received.Limit ?? uploadLimit) : WhatsAppErrors.ChatFileUnsupported;
            if (WhatsAppChatMediaPolicy.Find(file.MediaType) is not { } verified)
            {
                await FinishIntakeAsync(file, confirmed: false);
                return WhatsAppErrors.ChatFileUnsupported;
            }

            var caption = string.IsNullOrWhiteSpace(request.Text) ? null : request.Text.Trim();
            var result = await unitOfWork.ExecuteInTransactionAsync(c => SendVerifiedAsync(inbox, id, file, verified.Kind, caption, c),
                CommitPolicy.OnSuccess, ct);
            // Si la UoW arroja, el resultado del commit puede ser incierto. El diario resuelve los bytes que queden.
            await FinishIntakeAsync(file, result.IsSuccess);
            return result.IsSuccess ? WhatsAppChatFileDurableContributor.Response(result.Value) : result.Error;
        });

    private async Task<Result<Guid>> SendVerifiedAsync(WhatsAppInbox? inbox, Guid id, VerifiedFile file, WhatsAppMediaKind kind,
        string? caption, CancellationToken ct)
    {
        var stored = storedFiles.Add(file);
        var sent = await editor.SendFileAsync(inbox, id, new WhatsAppOutboundFile(stored.Id, file.OrganizationId, kind, caption), ct);
        if (sent.IsFailure) return sent.Error;
        links.Add(inbox is null ? PlatformWhatsAppChatFile.Outbound(sent.Value, stored.Id) : WhatsAppChatFile.Outbound(sent.Value, stored.Id));
        idempotency.Bind(WhatsAppChatFileDurableContributor.ReferenceKind, sent.Value.Id);
        return sent.Value.Id;
    }

    private async Task FinishIntakeAsync(VerifiedFile file, bool confirmed)
    {
        try
        {
            if (confirmed) await intake.ConfirmAsync(file, CancellationToken.None);
            else await intake.DiscardAsync(file, CancellationToken.None);
        }
        catch (Exception exception)
        {
            LogFileJournalActionFailed(logger, exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A WhatsApp chat file remains pending after a journal operation ({ExceptionType})")]
    private static partial void LogFileJournalActionFailed(ILogger logger, string exceptionType);
}
