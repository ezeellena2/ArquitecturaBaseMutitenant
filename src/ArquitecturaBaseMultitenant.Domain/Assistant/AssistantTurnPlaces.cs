namespace ArquitecturaBaseMultitenant.Domain.Assistant;

/// <summary>
/// Las consultas del Asistente que corren a la vez (KAN-708): hasta <see cref="DefaultPerOrganization"/> por organización, con
/// su clave o con la de Plataforma, y hasta <see cref="DefaultPlatformKey"/> en total con la clave de Plataforma, sumando todas
/// las organizaciones que la usan. Los dos números los fija Plataforma en su configuración del Asistente, dentro de estos topes.
/// </summary>
public static class AssistantTurnPlaces
{
    public const int Minimum = 1;
    public const int DefaultPerOrganization = 10;
    public const int MaxPerOrganization = 200;
    public const int DefaultPlatformKey = 50;
    public const int MaxPlatformKey = 2000;
}
