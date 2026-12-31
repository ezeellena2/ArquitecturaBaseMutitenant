using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Guarda las respuestas y quita la atribución personal al cumplirse la baja de cuenta.</summary>
public interface IHelpdeskMessageRepository
{
    const int BatchSize = 100;
    void Add(HelpdeskMessage message);
    void AddParticipant(HelpdeskParticipant participant);
    void AddFact(HelpdeskFact fact);
    Task<IReadOnlyList<(HelpdeskFact Fact, HelpdeskMessage Message)>> PublishedAsync(Guid requestId, Guid? after, CancellationToken ct);
    Task<string[]> KnownAsync(Guid requestId, string[] sourceIds, CancellationToken ct);
    Task<HelpdeskMessage?> FindOwnAsync(Guid messageId, Guid userId, Guid periodId, CancellationToken ct);
    Task<HelpdeskMessage?> NextAsync(Guid requestId, CancellationToken ct);
    Task ForgetAuthorAsync(Guid userId, CancellationToken ct);
}
