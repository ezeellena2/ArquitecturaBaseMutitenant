namespace ArquitecturaBaseMultitenant.Application.Models.Legal;

/// <summary>Entrega a cada participante la membresía que terminó y la organización en cuyo alcance corre el aviso.</summary>
public sealed record MembershipEndContext(Guid TenantId, Guid MemberId);
