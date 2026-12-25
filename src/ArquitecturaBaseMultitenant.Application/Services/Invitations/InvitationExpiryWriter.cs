using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Invitations;

/// <summary>
/// «Venció la invitación a …» (tablero Auditoria-Org): cada invitación que venció pendiente deja una entrada, una sola vez, con la
/// fecha en que venció y a nombre del Sistema, también si la registra quien la está cerrando. Lleva las empresas que la persona tiene
/// en ese momento, para que «Dónde» las nombre: quien se las va a sacar la llama antes. Corre dentro de la transacción del llamador.
/// </summary>
internal sealed class InvitationExpiryWriter(IInvitationRepository invitations, ICompanyMembershipRepository memberships,
    IAuditLog audit)
{
    /// <returns>Cuántas registró: las que ya estaban, o que otra transacción está cerrando o registrando, no cuentan.</returns>
    internal async Task<int> RecordAsync(IReadOnlyCollection<Invitation> candidates, DateTime nowUtc, CancellationToken ct)
    {
        var expired = candidates.Where(invitation => invitation.HasUnrecordedExpiry(nowUtc)).ToArray();
        if (expired.Length == 0) return 0;
        var claimed = await invitations.ClaimUnrecordedExpiriesAsync([.. expired.Select(invitation => invitation.Id)], ct);
        var companies = new Dictionary<Guid, Guid[]>();
        var recorded = 0;
        foreach (var invitation in expired.Where(invitation => claimed.Contains(invitation.Id)))
        {
            if (!companies.TryGetValue(invitation.MemberId, out var companyIds))
                companies[invitation.MemberId] = companyIds =
                [
                    .. (await memberships.ListForMemberAsync(invitation.MemberId, ct))
                        .Where(membership => membership.Status == CompanyMembershipStatus.Active)
                        .Select(membership => membership.CompanyId),
                ];
            if (!invitation.RecordExpiry(nowUtc)) continue;
            audit.Record(AuditAction.Updated, nameof(Invitation), invitation.Id, Changes(companyIds), invitation.ExpiresAtUtc,
                bySystem: true);
            recorded++;
        }

        return recorded;
    }

    private static Dictionary<string, object?> Changes(Guid[] companyIds)
    {
        var changes = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(Invitation.Status)] = Change(nameof(InvitationStatus.Pending), AuditChangeKeys.ExpiredInvitationStatus),
        };
        if (companyIds.Length > 0) changes[AuditChangeKeys.CompanyIds] = Change(null, companyIds);
        return changes;
    }

    private static Dictionary<string, object?> Change(object? oldValue, object? newValue) => new(StringComparer.Ordinal)
    {
        ["old"] = oldValue,
        ["new"] = newValue,
    };
}
