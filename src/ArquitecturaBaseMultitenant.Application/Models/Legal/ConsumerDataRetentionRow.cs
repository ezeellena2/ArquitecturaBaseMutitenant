using ArquitecturaBaseMultitenant.Application.Models.Retention;

namespace ArquitecturaBaseMultitenant.Application.Models.Legal;

/// <summary>Identifica la retención vencida y el alcance que se abre antes de iniciar su transacción.</summary>
public sealed record ConsumerDataRetentionRow(Guid RetentionId, Guid ConsumerTenantId, DateTime RetainUntilUtc);

/// <summary>Una copia sin reemplazar: hasta cuándo se retiene y, si el último intento falló, cuándo toca el próximo.</summary>
public sealed record PendingConsumerRetentionRow(Guid RetentionId, Guid ConsumerTenantId, DateTime RetainUntilUtc, DateTime? RetryAtUtc);

/// <summary>Una página de retenciones vencidas y desde dónde sigue la próxima, o null si ya no quedan.</summary>
public sealed record ConsumerDataRetentionPage(IReadOnlyList<ConsumerDataRetentionRow> Items, RetentionCursor? Next);
