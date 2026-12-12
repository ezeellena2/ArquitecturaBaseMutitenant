using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

public interface IPersonalWhatsAppAccountService
{
    Task<Result<PagedResult<PersonalWhatsAppChatResponse>>> ListAsync(PersonalWhatsAppChatListRequest request, CancellationToken ct);
}
