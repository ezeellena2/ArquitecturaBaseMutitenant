using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

public interface IPersonalWhatsAppChatLinkService
{
    Task<Result<RequestLoginCodeResponse>> SendCodeAsync(Guid linkId, CancellationToken ct);
    Task<Result<PersonalWhatsAppChatResponse>> LinkAsync(Guid linkId, VerifyPersonalWhatsAppChatRequest request, CancellationToken ct);
    Task<Result> UnlinkAsync(Guid linkId, CancellationToken ct);
}
