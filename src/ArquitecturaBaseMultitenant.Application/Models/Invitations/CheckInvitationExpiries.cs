using ArquitecturaBaseMultitenant.Application.Common.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Models.Invitations;

/// <summary>
/// A esa hora vence una invitación de la organización y, si nadie la aceptó, tiene que quedar en su auditoría (trabajo 4). Lleva solo la
/// organización y la fecha: cuáles vencieron se lee al consumirla.
/// </summary>
/// <param name="TenantId">La organización que invitó.</param>
/// <param name="DueUtc">La hora en que vence.</param>
public sealed record CheckInvitationExpiries(Guid? TenantId, DateTime DueUtc) : IQueuedMessage
{
    /// <summary>
    /// El de una invitación que vence a esa hora, redondeado al minuto que sigue: cargar miles de personas deja un aviso por minuto, y no
    /// uno por persona.
    /// </summary>
    public static CheckInvitationExpiries For(Guid tenantId, DateTime expiresAtUtc) =>
        new(tenantId, MessageQueueExtensions.NoticeTime(expiresAtUtc, TimeSpan.FromMinutes(1)));
}
