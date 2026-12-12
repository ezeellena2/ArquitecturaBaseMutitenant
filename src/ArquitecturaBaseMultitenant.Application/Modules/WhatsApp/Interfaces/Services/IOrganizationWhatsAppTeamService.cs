using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

public interface IOrganizationWhatsAppTeamService : IWhatsAppTeamService
{
    Task<Result<VersionResponse>> AssignAssistantAsync(Guid teamId, Guid? assistantId, uint? version, CancellationToken ct);
}
