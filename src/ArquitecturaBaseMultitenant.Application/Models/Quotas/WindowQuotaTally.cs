namespace ArquitecturaBaseMultitenant.Application.Models.Quotas;

/// <summary>Una reserva conjunta, o todos los cubos llenos y la espera hasta que renueven todos sus topes.</summary>
public sealed record WindowQuotaTally(IReadOnlyList<WindowQuotaKey> Full, int? RetryAfterSeconds)
{
    public bool Admitted => Full.Count == 0;
}
