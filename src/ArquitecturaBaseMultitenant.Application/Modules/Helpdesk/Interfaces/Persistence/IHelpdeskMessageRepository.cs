using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Guarda las respuestas y quita la atribución personal al cumplirse la baja de cuenta.</summary>
public interface IHelpdeskMessageRepository
{
    void Add(HelpdeskMessage message);
    Task ForgetAuthorAsync(Guid userId, CancellationToken ct);
}
