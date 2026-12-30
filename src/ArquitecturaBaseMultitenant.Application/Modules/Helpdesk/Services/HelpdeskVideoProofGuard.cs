using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>El anillo compartido protege el permiso por sesión. El propósito y la revisión separan otros mensajes protegidos.</summary>
internal sealed class HelpdeskVideoProofGuard(IPayloadProtector protector)
{
    private const string Purpose = "helpdesk:playback:v1:";

    internal HelpdeskVideoReceipt Issue(HelpdeskPlaybackGrant grant)
    {
        var payload = Purpose + JsonSerializer.Serialize(grant);
        return new(protector.Protect(payload, grant.SessionId), grant.ExpiresAtUtc);
    }

    internal HelpdeskPlaybackGrant? Read(string proof, HelpdeskVideoSession session)
    {
        if (string.IsNullOrWhiteSpace(proof)) return null;
        var payload = protector.TryUnprotect(proof, session.SessionId);
        if (payload is null || !payload.StartsWith(Purpose, StringComparison.Ordinal)) return null;
        try
        {
            var grant = JsonSerializer.Deserialize<HelpdeskPlaybackGrant>(payload.AsSpan(Purpose.Length));
            return grant is not null && Matches(grant, session) ? grant : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static bool Matches(HelpdeskPlaybackGrant grant, HelpdeskVideoSession session) =>
        grant.Viewer is { } viewer && grant.SessionId == session.SessionId && viewer.UserId == session.UserId
        && grant.ExpiresAtUtc.Kind == DateTimeKind.Utc && grant.ExpiresAtUtc <= session.ExpiresAtUtc
        && (session.Access == Access.Business
            ? viewer.TenantId == session.TenantId && viewer.PeriodId.HasValue && grant.Target.ParentId is null
            : session.Access == Access.Platform && viewer.PeriodId is null && grant.Target.ParentId == viewer.TenantId);
}
