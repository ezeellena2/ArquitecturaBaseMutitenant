namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>Los topes técnicos de las lecturas del catálogo, iguales para todos los canales (ADR 0074).</summary>
public static class CapabilityLimits
{
    /// <summary>Las filas de una página de una lectura, como mucho; también el tamaño por defecto.</summary>
    public const int PageRows = 20;
    /// <summary>El otro tamaño de página que acepta una lectura.</summary>
    public const int SmallPageRows = 10;
    /// <summary>Las filas agregadas que devuelve el reporte en un turno o llamada MCP.</summary>
    public const int ReportRows = 50;
    /// <summary>El mayor entero que acepta un parámetro <c>integer</c>.</summary>
    public const int MaxInteger = 1_000_000;
    /// <summary>El largo máximo de un parámetro de texto; un <c>cursor</c> acepta <see cref="MaxCursorLength"/>.</summary>
    public const int MaxTextLength = 100;
    public const int MaxCursorLength = 2048;
    /// <summary>
    /// Lo que puede tardar una sentencia en el alcance de solo lectura (<c>SET LOCAL statement_timeout</c>); más es
    /// <c>Reports.Query.Timeout</c>.
    /// </summary>
    public static readonly TimeSpan StatementTimeout = TimeSpan.FromSeconds(5);
}
