namespace ArquitecturaBaseMultitenant.Application.Services.Messaging;

/// <summary>Plazo fijo, contado desde el cierre del envío, y tamaño de lote de la purga física del outbox (KAN-63).</summary>
internal static class OutboxRetentionPolicy
{
    internal static readonly TimeSpan RetentionPeriod = TimeSpan.FromDays(30);
    internal const int BatchSize = 100;
}
