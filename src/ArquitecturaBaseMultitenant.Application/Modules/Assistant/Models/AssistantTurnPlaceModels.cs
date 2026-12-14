namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>Las consultas que corren a la vez (KAN-708), como las fijó Plataforma.</summary>
public sealed record AssistantTurnPlaceLimitsRow(int PerOrganization, int PlatformKey);

/// <summary>
/// KAN-708: lo que cuenta para dar lugar a una consulta. En su organización, las que corren (con el lease vivo) y las pendientes
/// más viejas; con la clave de Plataforma, las que corren con esa clave y las que esperan antes, de todas las organizaciones.
/// </summary>
public sealed record AssistantTurnLoad(int OrganizationRunning, int OrganizationAhead, int PlatformKeyRunning, int PlatformKeyAhead);

/// <summary>
/// KAN-708: si la consulta empieza o espera, cuántas tiene delante, y si después de empezar queda lugar para despertar a la que
/// sigue en su organización o con la clave de Plataforma.
/// </summary>
public sealed record AssistantTurnPlace(bool Starts, int Ahead, bool OrganizationRoom, bool PlatformKeyRoom);
