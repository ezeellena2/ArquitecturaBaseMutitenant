namespace ArquitecturaBaseMultitenant.Api.Contracts.Account;

/// <summary>Confirma la dirección mostrada en Mi cuenta y la oculta al registrar la solicitud.</summary>
public sealed record RequestDataExportHttpRequest(string? ConfirmedEmail)
{
    public override string ToString() => nameof(RequestDataExportHttpRequest);
}
