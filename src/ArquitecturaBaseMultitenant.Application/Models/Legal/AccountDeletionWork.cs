namespace ArquitecturaBaseMultitenant.Application.Models.Legal;

/// <summary>Una baja vencida que tomó esta copia, con su reserva ya guardada.</summary>
public sealed record AccountDeletionClaim(Guid UserId, Guid LeaseId);

/// <summary>Transporta el lease de una baja reclamada y sus organizaciones para procesar cada alcance por separado.</summary>
public sealed record AccountDeletionWork(Guid UserId, Guid LeaseId, IReadOnlyList<AccountDeletionTenantRow> Tenants);
