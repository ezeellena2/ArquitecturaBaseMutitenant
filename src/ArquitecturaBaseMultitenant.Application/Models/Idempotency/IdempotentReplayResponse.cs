

namespace ArquitecturaBaseMultitenant.Application.Models.Idempotency;

public abstract record IdempotentReplayResponse(IdempotentReference Reference)
{
    public abstract object? ResponseValue { get; }

    public static IdempotentReplayResponse<T> Json<T>(
        string kind,
        Guid targetId,
        int statusCode,
        T value,
        string? location = null) =>
        new(new IdempotentReference(kind, targetId, statusCode, location), value);

    public static IdempotentReplayResponse Empty(
        string kind,
        Guid targetId,
        int statusCode,
        string? location = null) =>
        new IdempotentEmptyReplayResponse(new IdempotentReference(kind, targetId, statusCode, location));
}

public sealed record IdempotentReplayResponse<T>(IdempotentReference Reference, T Value) : IdempotentReplayResponse(Reference)
{
    public override object? ResponseValue => Value;
}

internal sealed record IdempotentEmptyReplayResponse(IdempotentReference Reference) : IdempotentReplayResponse(Reference)
{
    public override object? ResponseValue => null;
}
