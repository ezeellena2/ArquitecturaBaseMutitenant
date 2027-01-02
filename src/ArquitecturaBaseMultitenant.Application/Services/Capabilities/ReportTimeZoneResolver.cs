using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Capabilities;

/// <summary>
/// La zona en que un reporte filtra y agrupa las fechas, la misma en la tarjeta y en la planilla: la de la organización o, para un
/// operador de Plataforma, que no tiene una, la de su perfil. Sin ninguna, UTC.
/// </summary>
public sealed class ReportTimeZoneResolver(ICurrentUser user, IUserRepository accounts, ITenantSettingsReader settings)
{
    public async Task<string> ResolveAsync(CancellationToken cancellationToken)
    {
        var zone = user is { Access: Access.Platform, UserId: { } operatorId }
            ? (await accounts.GetByIdAsync(operatorId, cancellationToken))?.TimeZoneId
            : (await settings.FindCurrentAsync(cancellationToken))?.DefaultTimeZoneId;
        return string.IsNullOrWhiteSpace(zone) ? TimeZoneInfo.Utc.Id : zone;
    }
}
