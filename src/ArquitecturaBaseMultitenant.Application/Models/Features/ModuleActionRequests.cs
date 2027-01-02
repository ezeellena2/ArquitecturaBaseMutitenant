namespace ArquitecturaBaseMultitenant.Application.Models.Features;

/// <summary>El pedido de un módulo, con la clave que la ruta lleva en su dirección.</summary>
public sealed record RequestModuleActionRequest(string Key);

/// <summary>La cancelación de un pedido de módulo y la versión que mostró la propuesta.</summary>
public sealed record WithdrawModuleActionRequest(Guid RequestId, uint Version);
