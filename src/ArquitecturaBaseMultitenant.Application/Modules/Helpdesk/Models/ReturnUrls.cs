namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Rutas de vuelta al pedido para el recibo de la organización y la bandeja de Plataforma.</summary>
internal static class ReturnUrls
{
    public static string Request(Guid id) => $"/org/soporte/{id:D}";
    public static string Incident(Guid id) => $"{Request(id)}?scope=all&incident=1";
    public static string PlatformRequest(Guid id) => $"/plataforma/soporte/{id:D}";
}
