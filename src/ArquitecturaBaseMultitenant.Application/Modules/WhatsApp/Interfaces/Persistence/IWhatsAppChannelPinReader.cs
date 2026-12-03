namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>
/// El PIN de registro cifrado del mismo dueño (Organización o Plataforma), leído antes del alta y fuera de la transacción:
/// volver a conectar el mismo número —vigente o desconectado— lo registra en Meta con el PIN que ya tiene, sin compartirlo
/// nunca entre distintas organizaciones (KAN-287).
/// </summary>
public interface IWhatsAppChannelPinReader
{
    /// <summary>El último PIN cifrado del número para ese dueño; prioriza un canal vigente y nunca cruza organizaciones.</summary>
    Task<WhatsAppChannelPinRow?> FindLatestAsync(Guid? organizationId, string phoneNumberId, CancellationToken ct);
}

public sealed record WhatsAppChannelPinRow(Guid ChannelId, byte[] EncryptedPin)
{
    public override string ToString() => nameof(WhatsAppChannelPinRow);
}
