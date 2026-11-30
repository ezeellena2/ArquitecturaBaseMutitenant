namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;

/// <summary>
/// Admite hasta un tope por clave en una ventana corta de caché compartida (Redis). Devuelve <see langword="null"/> si
/// Redis no está configurado o no responde en ese instante para que quien la usa cuente en su respaldo durable.
/// </summary>
public interface ISecondWindowCounter
{
    Task<bool?> TryAdmitAsync(string key, int limit, DateTime expiresAtUtc, CancellationToken cancellationToken);
}
