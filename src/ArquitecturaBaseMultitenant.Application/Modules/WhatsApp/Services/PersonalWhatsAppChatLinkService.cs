using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Confirma por código el vínculo personal y corta el acceso al desvincular el chat.</summary>
internal sealed class PersonalWhatsAppChatLinkService(PersonalWhatsAppChatLinkGuard guard, PersonalWhatsAppLinkCodeIssuer codes,
    IWhatsAppConversationLinkRepository links, WhatsAppLiveNoticeIssuer liveNotices, IUnitOfWork unitOfWork,
    IRequestValidator validator, TimeProvider clock, ILogger<PersonalWhatsAppChatLinkService> logger) : IPersonalWhatsAppChatLinkService
{
    public Task<Result<RequestLoginCodeResponse>> SendCodeAsync(Guid linkId, CancellationToken ct) =>
        OperationLog.RunAsync<RequestLoginCodeResponse>(logger, clock, "SendPersonalWhatsAppLinkCode", async () =>
        {
            var proof = await guard.FindProofAsync(linkId, ct);
            if (proof.IsFailure) return proof.Error;
            return await unitOfWork.ExecuteInTransactionAsync<Result<RequestLoginCodeResponse>>(async token =>
            {
                var chat = await guard.LockProofAsync(linkId, proof.Value, token);
                if (chat.IsFailure) return chat.Error;
                if (chat.Value.Link.State == WhatsAppConversationLinkState.Linked) return WhatsAppErrors.ChatAlreadyLinked;
                return await codes.SendAsync(chat.Value, proof.Value.Destination, token);
            }, CommitPolicy.OnSuccess, ct);
        });

    public Task<Result<PersonalWhatsAppChatResponse>> LinkAsync(Guid linkId, VerifyPersonalWhatsAppChatRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PersonalWhatsAppChatResponse>(logger, clock, "LinkPersonalWhatsAppChat", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var proof = await guard.FindProofAsync(linkId, ct);
            if (proof.IsFailure) return proof.Error;
            // Los intentos incorrectos quedan registrados en el mismo código que limita las verificaciones de ingreso.
            return await unitOfWork.ExecuteInTransactionAsync<Result<PersonalWhatsAppChatResponse>>(async token =>
            {
                var loaded = await guard.LockProofAsync(linkId, proof.Value, token);
                if (loaded.IsFailure) return loaded.Error;
                var chat = loaded.Value;
                if (chat.Link.State == WhatsAppConversationLinkState.Linked) return LoginCodeErrors.AlreadyUsed;
                var verified = await codes.VerifyAsync(chat, proof.Value.Destination, request.Code!, token);
                if (verified.IsFailure) return verified.Error;

                var link = chat.Link;
                link.Link(chat.Account.DisplayName, clock.GetUtcNow().UtcDateTime);
                liveNotices.Personal(link.AccountId, link.Id);
                return PersonalWhatsAppChatResponseBuilder.Describe(chat.Organization,
                    new PersonalWhatsAppChatLinkRow(link.Id, link.BusinessTenantId, link.State, link.LastInboundAtUtc, link.DisplayNumber), null);
            }, CommitPolicy.OnAnyResult, ct);
        });

    public Task<Result> UnlinkAsync(Guid linkId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "PersonalWhatsAppUnlink", () =>
            unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                var link = await guard.LockOwnedAsync(linkId, token);
                if (link is null) return Result.Failure(WhatsAppErrors.LinkNotFound);
                if (link.State == WhatsAppConversationLinkState.Unlinked && link.PendingCodeId is null
                    && link.AssistantAllowedAtUtc is null) return Result.Success();
                await links.RemoveCopiesAsync(link.Id, token);
                link.Unlink();
                liveNotices.Personal(link.AccountId, link.Id);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));
}
