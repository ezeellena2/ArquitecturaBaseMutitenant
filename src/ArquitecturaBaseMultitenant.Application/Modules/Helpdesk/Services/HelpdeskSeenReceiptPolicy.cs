using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>El comprobante queda ligado al pedido, la organización y el período, incluso entre réplicas.</summary>
internal sealed class HelpdeskSeenReceiptPolicy(IPayloadProtector protector)
{
    internal string Issue(Guid tenantId, Guid requestId, Guid userId, Guid periodId, long revision) =>
        protector.Protect(Prefix(requestId, userId, periodId) + VersionWireFormatter.Format(revision), tenantId);

    internal long? Read(HelpdeskMemberAccess member, Guid requestId, string receipt)
    {
        if (string.IsNullOrWhiteSpace(receipt)) return null;
        var prefix = Prefix(requestId, member.UserId, member.PeriodId);
        var payload = protector.TryUnprotect(receipt, member.TenantId);
        return payload is not null && payload.StartsWith(prefix, StringComparison.Ordinal)
            && long.TryParse(payload.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var revision)
            ? revision : null;
    }

    private static string Prefix(Guid requestId, Guid userId, Guid periodId) =>
        $"helpdesk.seen.v1:{requestId:N}:{userId:N}:{periodId:N}:";
}
