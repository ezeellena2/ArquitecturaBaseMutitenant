namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormTemplateUsageRepository
{
    Task LockAsync(Guid templateId, CancellationToken ct);

    Task<bool> HasOrganizationUseAsync(Guid templateId, CancellationToken ct);

    Task IncrementAsync(Guid templateId, CancellationToken ct);
}
