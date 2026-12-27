namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>
/// Quién pudo empezar a recibir avisos con lo que confirma una transacción: las cuentas que verificaron un correo o pasaron a tener uno
/// principal, volvieron a estar activas, entraron a una organización, recibieron un rol o sumaron un permiso de Plataforma, las
/// organizaciones que volvieron a estar activas, el correo de soporte y las organizaciones donde un rol sumó permisos.
/// Lleva solo ids y no dice que puedan recibirlos: eso se comprueba después de confirmar.
/// </summary>
public sealed record NoticeRecipientChange(IReadOnlyCollection<Guid> UserIds, IReadOnlyCollection<Guid> OrganizationIds, bool SupportEmail,
    IReadOnlyCollection<Guid> RoleOrganizationIds);
