namespace ArquitecturaBaseMultitenant.Application.Models.Legal;

/// <summary>Una baja vencida que tomó esta copia, con su reserva ya guardada.</summary>
public sealed record AccountDeletionClaim(Guid UserId, Guid LeaseId);

/// <summary>
/// El intento de tomar una cuenta para su baja. Sin reclamo, dice cuándo volver a intentar si la baja sigue pedida y no se pudo: la tiene
/// otra copia o todavía no es la hora. Sin nada, se canceló o ya se cumplió.
/// </summary>
public sealed record AccountDeletionReservation(AccountDeletionClaim? Claim, DateTime? RetryAtUtc);

/// <summary>Una baja pedida y la hora en que se cumple.</summary>
public sealed record ScheduledAccountDeletionRow(Guid UserId, DateTime ScheduledForUtc);

/// <summary>Transporta el lease de una baja reclamada y sus organizaciones para procesar cada alcance por separado.</summary>
public sealed record AccountDeletionWork(Guid UserId, Guid LeaseId, IReadOnlyList<AccountDeletionTenantRow> Tenants);
