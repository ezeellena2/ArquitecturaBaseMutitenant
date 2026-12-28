namespace ArquitecturaBaseMultitenant.Application.Models.Legal;

/// <summary>Confirma la dirección mostrada en Mi cuenta y la oculta al registrar la solicitud.</summary>
public sealed record RequestDataExportRequest(string? ConfirmedEmail)
{
    public override string ToString() => nameof(RequestDataExportRequest);
}
