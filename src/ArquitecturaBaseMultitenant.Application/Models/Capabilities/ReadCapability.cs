using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>
/// Una lectura del catálogo (ADR 0074): la misma consulta de una pantalla, declarada una vez para el Asistente y el MCP. Es un
/// dato: la ejecuta su <c>ReadSource</c> y la autoriza <c>CapabilityInvoker</c>. <see cref="Key"/> es la clave que hoy guardan
/// los turnos y traduce el front (<c>org_users</c>, <c>my_account</c>…): no cambia sin versión nueva (ADR 0060).
/// </summary>
/// <param name="Key">La clave de la lectura, sin versión.</param>
/// <param name="Version">Su versión: cambiar sus parámetros o lo que devuelve es una nueva.</param>
/// <param name="Access">El acceso que pide, o <c>null</c> si vale en cualquiera.</param>
/// <param name="Permissions">Los permisos que pide, todos a la vez; vacío si alcanza con el acceso.</param>
/// <param name="Module">La clave del módulo que la prende, o <c>null</c> en el núcleo.</param>
/// <param name="Parameters">Sus parámetros, de los que sale el esquema JSON.</param>
/// <param name="Requires">Una condición estática más del canal, como una opción de configuración; <c>null</c> si no hay.</param>
/// <param name="AnyOfPermissions">Permisos alternativos: alcanza con tener al menos uno (además de <paramref name="Permissions"/>).</param>
public sealed record ReadCapability(string Key, int Version, Access? Access, IReadOnlyList<string> Permissions,
    string? Module, IReadOnlyList<CapabilityParameter> Parameters, Func<bool>? Requires = null,
    IReadOnlyList<string>? AnyOfPermissions = null)
{
    /// <summary>Por qué canales se ofrece y se ejecuta esta lectura.</summary>
    public required CapabilityExposure Exposure { get; init; }

    /// <summary>Otros módulos exigidos por las rutas de la lectura, además de su módulo principal.</summary>
    public IReadOnlyList<string> AlsoRequires { get; init; } = [];
    public IReadOnlyList<string> Modules => Module is null ? AlsoRequires : [Module, .. AlsoRequires];

    /// <summary>Permiso adicional cuando una lectura compartida tiene una puerta distinta en cada acceso.</summary>
    public IReadOnlyDictionary<Access, string>? AccessPermissions { get; init; }

    public IReadOnlyList<string> PermissionsFor(Access? access) =>
        access is { } current && AccessPermissions?.TryGetValue(current, out var gate) == true ? [.. Permissions, gate] : Permissions;

    /// <summary>Rutas relativas al valor devuelto que pueden traer texto escrito por terceros. Nunca son instrucciones.</summary>
    public IReadOnlyList<string> ExternalText { get; init; } = [];

    /// <summary>Las rutas HTTP que muestran lo mismo en la aplicación.</summary>
    public required IReadOnlyList<string> Routes { get; init; }

    /// <summary>La clave de la pantalla donde se ve este dato, o <c>null</c> explícito si no tiene pantalla.</summary>
    public required CapabilityScreen? Screen { get; init; }
}
