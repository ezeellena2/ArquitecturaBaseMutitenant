namespace ArquitecturaBaseMultitenant.Application.Models.Legal;

/// <summary>Identifica el adjunto de la cuenta, independiente de la organización de la sesión.</summary>
public static class DataExportFile
{
    public const string Use = "identity:data-export";
    public const string Name = "mis-datos.json";
}
