using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Ni leer todos ni el aviso anterior permiten recibir novedades de otro participante.</summary>
internal sealed class HelpdeskNoticePolicy(IHelpdeskNoticeAudienceReader reader, TimeProvider clock) : IHelpdeskNoticePolicy
{
    public async Task<ServiceNotice?> AuthorizeAsync(ServiceNoticeTarget target, Guid phoneMethodId, CancellationToken ct)
    {
        if (phoneMethodId == Guid.Empty) return null;
        var row = await reader.ReadCurrentAsync(target, phoneMethodId, ct);
        if (row is null || row.Target != target || row.State != OutboxStatus.Pending ||
            row.VerifiedRecipient != new ServiceNoticeRecipient(target.UserId, phoneMethodId) ||
            !CanRead(row) || row.MutedUntilUtc > clock.GetUtcNow().UtcDateTime) return null;

        var facts = row.Facts.Where(f => f.TenantId == target.TenantId && f.RequestId == target.RequestId &&
            f.Episode == target.Episode && f.Id != Guid.Empty && !f.Withdrawn && f.Revision > 0 &&
            f.Revision <= row.ThroughRevision && row.Choices.Allows(f.Kind)).Select(f => f.Id).Distinct().Order().ToArray();
        return facts.Length == 0 ? null : new(target, row.Organization, ReturnUrls.Request(target.RequestId), facts,
            row.VerifiedRecipient);
    }

    // El adaptador correlaciona el mensaje citado con el envío aceptado y verifica la cuenta de quien contesta.
    // La respuesta entrante nunca se copia al pedido. Tampoco se amplía el acceso por conocer el enlace.
    public async Task<string?> ReplyLinkAsync(ServiceNoticeTarget target, Guid verifiedUserId, CancellationToken ct, Guid? phoneMethodId = null)
    {
        if (verifiedUserId != target.UserId) return null;
        var row = await reader.ReadCurrentAsync(target, phoneMethodId, ct);
        return row is { State: OutboxStatus.Sent } && row.Target == target && CanRead(row)
            ? ReturnUrls.Request(target.RequestId) : null;
    }

    private static bool CanRead(HelpdeskNoticeAudienceRow row)
    {
        var target = row.Target;
        var member = row.Member;
        return target.MessageId != Guid.Empty && target.RequestId != Guid.Empty && target.Episode != Guid.Empty &&
            row.Enabled && row.Participates && member.CanRequest && member.TenantId == target.TenantId &&
            member.UserId == target.UserId && member.PeriodId == target.PeriodId &&
            row.Scope.Status != HelpdeskRequestStatus.Deleted && member.Policy.CanRead(row.Scope, row.Participates) &&
            (row.Scope.Visibility == HelpdeskVisibility.Shared || member.Policy.IsOwn(row.Scope));
    }
}
