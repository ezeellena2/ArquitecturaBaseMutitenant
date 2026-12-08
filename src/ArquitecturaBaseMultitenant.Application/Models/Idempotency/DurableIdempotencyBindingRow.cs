namespace ArquitecturaBaseMultitenant.Application.Models.Idempotency;

public sealed record DurableIdempotencyBindingRow(
    Guid Id,
    string Kind,
    string Route,
    string BodyHash,
    Guid TargetId,
    DateTime CreatedAtUtc);
