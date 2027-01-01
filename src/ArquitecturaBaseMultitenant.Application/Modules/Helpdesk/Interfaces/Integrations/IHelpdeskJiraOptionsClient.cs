using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>La carga HTTP precede a la reserva. La revalidación solo consulta la configuración local.</summary>
public interface IHelpdeskJiraOptionsClient
{
    Task<HelpdeskJiraSelection?> ReadOptionsAsync(HelpdeskTicketTarget target, int revision, HelpdeskRequestType type,
        Guid authorizationId, DateTime expiresAtUtc, CancellationToken ct);

    Task<bool> IsCurrentAsync(HelpdeskJiraSelection selection, HelpdeskTicketTarget target, int revision,
        HelpdeskRequestType type, Guid authorizationId, CancellationToken ct);
}

/// <summary>Opciones de creación para un intento, una instalación y una versión de la conexión de Jira de Plataforma.</summary>
public sealed record HelpdeskJiraSelection(HelpdeskTicketTarget Target, int Revision, HelpdeskRequestType Type,
    Guid AuthorizationId, uint ConnectionVersion, string Installation, string IssueTypeId, DateTime ExpiresAtUtc,
    IReadOnlyList<RequestClassificationOption> Priorities, IReadOnlyList<RequestClassificationOption> Components)
{
    internal HelpdeskClassificationOptionsRow Selection => new(Target, Revision, Type, new(AuthorizationId, Priorities, Components));

    public override string ToString() => nameof(HelpdeskJiraSelection);
}
