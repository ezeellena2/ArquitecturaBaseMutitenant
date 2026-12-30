using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Lee primero el alcance sin texto y después la página acotada a la organización vigente.</summary>
public interface IHelpdeskMessageReader
{
    Task<HelpdeskThreadScopeRow?> ScopeAsync(Guid requestId, HelpdeskMemberAccess member, CancellationToken ct);
    Task<HelpdeskMessagePageRow> PageAsync(Guid requestId, string? after, int limit, long revision, CancellationToken ct);
}
