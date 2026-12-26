namespace ArquitecturaBaseMultitenant.Application.Models.Legal;

/// <summary>Una baja vencida que tomó esta copia, con su reserva ya guardada.</summary>
public sealed record AccountDeletionClaim(Guid UserId, Guid LeaseId);

/// <summary>Cómo queda la reserva de una baja al empezar un paso.</summary>
public enum AccountDeletionLease
{
    /// <summary>Venció, es de otra copia o la baja ya no corresponde.</summary>
    Lost,

    /// <summary>Todavía le alcanza.</summary>
    Kept,

    /// <summary>Vence más tarde que antes.</summary>
    Moved,
}

/// <summary>Una baja pedida: la hora en que se cumple y, si alguien la tomó, hasta cuándo la tiene.</summary>
public sealed record ScheduledAccountDeletionRow(Guid UserId, DateTime ScheduledForUtc, DateTime? LeaseExpiresAtUtc)
{
    /// <summary>La hora en que toca: su fecha o, si está tomada, cuando vence la reserva.</summary>
    public DateTime DueAtUtc => LeaseExpiresAtUtc is { } until && until > ScheduledForUtc ? until : ScheduledForUtc;
}

/// <summary>Transporta el lease de una baja reclamada y sus organizaciones para procesar cada alcance por separado.</summary>
public sealed record AccountDeletionWork(Guid UserId, Guid LeaseId, IReadOnlyList<AccountDeletionTenantRow> Tenants);
