namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

internal enum DispatchAction
{
    Reject,
    Defer,
    Forward,
    Ack
}

/// <summary>Defer exige confirmar la nueva entrega persistente antes de confirmar la anterior (ADR 0083).</summary>
internal readonly record struct DispatchDecision(DispatchAction Action, DateTimeOffset? RetryAt = null);
