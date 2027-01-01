using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Contrasta las opciones con la conexión local sin disponer del cliente HTTP ni del protector de claves.</summary>
internal sealed class HelpdeskJiraSelectionReader(IOptions<HelpdeskOptions> options, TimeProvider clock,
    IJiraConnectionRepository connections) : IHelpdeskJiraSelectionReader
{
    public async Task<bool> IsCurrentAsync(HelpdeskJiraSelection selection, HelpdeskTicketTarget target, int revision,
        HelpdeskRequestType type, Guid authorizationId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var row = selection;
        if (target != row.Target || revision != row.Revision || type != row.Type || authorizationId != row.AuthorizationId
            || !target.IsValid || revision < 1 || authorizationId == Guid.Empty || selection.ExpiresAtUtc.Kind != DateTimeKind.Utc)
            return false;
        var current = await connections.FindAsync(ct);
        ct.ThrowIfCancellationRequested();
        return current is { LastTestSucceeded: true, Version: > 0 } && current.Version == selection.ConnectionVersion
            && options.Value.CustomerLabel == selection.Installation && IssueType(type) == selection.IssueTypeId
            && clock.GetUtcNow().UtcDateTime < selection.ExpiresAtUtc;
    }

    internal string? IssueType(HelpdeskRequestType type) => options.Value.Jira.ProjectKey != "SOP" ? null : type switch
    {
        HelpdeskRequestType.Problem => options.Value.Jira.ProblemIssueTypeId,
        HelpdeskRequestType.Improvement => options.Value.Jira.ImprovementIssueTypeId,
        _ => null,
    };
}
