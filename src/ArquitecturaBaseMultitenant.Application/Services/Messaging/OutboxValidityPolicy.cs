using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Services.Messaging;

/// <summary>
/// Provee las cinco vigencias aprobadas por defecto de la cola de salida (ADR 0066, enmienda 2026-12-08, KAN-471) hasta que
/// Configuración de Plataforma conecte su edición visual en <c>KAN-475</c> (regla 270).
/// </summary>
internal sealed class OutboxValidityPolicy : IOutboxValidityPolicy
{
    public static OutboxValidityPolicy Default { get; } = new();

    public ValueTask<OutboxValidityPeriods> GetPeriodsAsync(CancellationToken cancellationToken) =>
        ValueTask.FromResult(OutboxValidityPeriods.Default);
}
