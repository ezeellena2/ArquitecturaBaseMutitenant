using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// «Mensajes» de la persona (ADR 0038, D5): sus conversaciones vinculadas, para leer, desde que las vinculó.
/// </summary>
internal sealed class PersonalWhatsAppService(IWhatsAppConversationLinkReader reader, IRequestValidator validator,
    TimeProvider clock, ILogger<PersonalWhatsAppService> logger)
    : IPersonalWhatsAppService
{
    public Task<Result<PagedResult<PersonalWhatsAppConversationResponse>>> ListAsync(PersonalWhatsAppConversationListRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PagedResult<PersonalWhatsAppConversationResponse>>(logger, clock, "PersonalWhatsAppList", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var page = await reader.ListAsync(request, cancellationToken);
            return page.Map(row => row.Response());
        });

    public Task<Result<PersonalWhatsAppConversationDetailResponse>> GetAsync(Guid id, WhatsAppConversationMessagesRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PersonalWhatsAppConversationDetailResponse>(logger, clock, "PersonalWhatsAppGet", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            if (await reader.FindAsync(id, cancellationToken) is not { } conversation) return WhatsAppErrors.LinkNotFound;
            return new PersonalWhatsAppConversationDetailResponse(conversation.Response(),
                WhatsAppConversationResponseBuilder.WithFailureTexts(await reader.ListMessagesAsync(id, request, cancellationToken))
                    .Map(message => message.WithoutFiles()));
        });
}
