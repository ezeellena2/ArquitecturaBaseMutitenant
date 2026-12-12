using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

public interface IAssistantChannelExpiryService
{
    Task<Result> ExpireAsync(AssistantChannelExpiryRow expired, CancellationToken ct);
}
