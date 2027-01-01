namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>Foto transitoria a validar por la entrada de archivos del receptor. Sin nombre del remitente.</summary>
public sealed record ServiceRequestPhoto(string MediaType, string Sha256, byte[] Content)
{
    public override string ToString() => nameof(ServiceRequestPhoto);
}
