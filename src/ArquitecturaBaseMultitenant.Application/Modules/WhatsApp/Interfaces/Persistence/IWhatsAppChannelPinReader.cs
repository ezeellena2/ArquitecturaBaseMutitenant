namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>
/// El PIN de registro cifrado de un número vigente, leído antes del alta y fuera de la transacción: volver a conectar el mismo
/// número lo registra en Meta con el PIN que ya tiene, porque con la verificación en dos pasos puesta otro da el error 133005.
/// </summary>
public interface IWhatsAppChannelPinReader
{
    /// <summary>El PIN cifrado del número vigente; null si está desconectado o no tiene (coexistencia o configuración).</summary>
    Task<WhatsAppChannelPinRow?> FindAsync(Guid channelId, CancellationToken ct);
}

public sealed record WhatsAppChannelPinRow(Guid ChannelId, byte[] EncryptedPin)
{
    public override string ToString() => nameof(WhatsAppChannelPinRow);
}
