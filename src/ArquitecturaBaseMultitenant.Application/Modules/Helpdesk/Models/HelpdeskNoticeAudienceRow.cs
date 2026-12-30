using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Preferencias de un período de membresía en una organización, independientes de la campana.</summary>
internal sealed record HelpdeskNoticeChoices(bool Reply, bool Resolution, bool Reopening)
{
    internal bool Allows(HelpdeskFactKind kind) => kind switch
    {
        HelpdeskFactKind.Reply => Reply,
        HelpdeskFactKind.Resolution => Resolution,
        HelpdeskFactKind.Reopening => Reopening,
        _ => false
    };
}

/// <summary>Proyección mínima del hecho, sin autor, título, texto ni adjuntos.</summary>
internal sealed record HelpdeskNoticeFact(Guid Id, Guid TenantId, Guid RequestId, Guid Episode, long Revision,
    HelpdeskFactKind Kind, bool Withdrawn);

/// <summary>Estado actual de una entrega ya agrupada por pedido, episodio y destinatario.</summary>
internal sealed record HelpdeskNoticeAudienceRow(ServiceNoticeTarget Target, HelpdeskMemberAccess Member,
    HelpdeskRequestScope Scope, bool Enabled, bool Participates, DateTime? MutedUntilUtc, HelpdeskNoticeChoices Choices,
    OutboxStatus State, long ThroughRevision, IReadOnlyList<HelpdeskNoticeFact> Facts, string Organization,
    ServiceNoticeRecipient? VerifiedRecipient);
