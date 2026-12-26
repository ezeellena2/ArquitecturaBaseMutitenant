namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>
/// Quién pudo empezar a recibir avisos con lo que confirma una transacción: las cuentas que verificaron un correo o pasaron a tener uno
/// principal, volvieron a estar activas, entraron a una organización o recibieron un rol, las organizaciones que volvieron a estar activas
/// y el correo de soporte.
/// Lleva solo ids y no dice que puedan recibirlos: eso se comprueba después de confirmar.
/// </summary>
public sealed record NoticeRecipientChange(IReadOnlyCollection<Guid> UserIds, IReadOnlyCollection<Guid> OrganizationIds, bool SupportEmail);
