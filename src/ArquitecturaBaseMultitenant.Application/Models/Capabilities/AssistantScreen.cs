using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>
/// Qué registro se relee cuando la persona pregunta desde una pantalla de detalle: tipo enviado por el front, lectura del
/// catálogo que lo trae y parámetros que reciben el identificador del registro y, si hace falta, el del padre.
/// </summary>
public sealed record AssistantScreenRecord(string Type, string Read, int Version, string Parameter, string? ParentParameter = null)
{
    /// <summary>Permiso adicional de la lectura cuando la pantalla se abre sin poder consultar la ficha.</summary>
    public string? RequiredPermission { get; init; }
}

/// <summary>
/// Una pantalla privada donde aparece el ícono del Asistente: su clave, su acceso, la dirección del front que la identifica,
/// los permisos y módulos que la abren, el registro que puede releer y los artículos de ayuda que la explican.
/// </summary>
public sealed record AssistantScreen(string Key, Access Access, string Route)
{
    /// <summary>Todos los permisos que deben cumplirse a la vez para abrir esta pantalla.</summary>
    public IReadOnlyList<string> Permissions { get; init; } = [];

    /// <summary>Permisos alternativos: alcanza con tener al menos uno (además de <see cref="Permissions"/>).</summary>
    public IReadOnlyList<string>? AnyOfPermissions { get; init; }

    /// <summary>La clave del módulo que habilita la pantalla, o <c>null</c> si es del núcleo.</summary>
    public string? Module { get; init; }

    /// <summary>Otros módulos que también deben estar encendidos para abrir la pantalla.</summary>
    public IReadOnlyList<string> AlsoRequires { get; init; } = [];

    /// <summary>Todos los módulos necesarios para esta pantalla (<see cref="Module"/> y <see cref="AlsoRequires"/>).</summary>
    public IReadOnlyList<string> Modules => Module is null ? AlsoRequires : [Module, .. AlsoRequires];

    /// <summary>La lectura con que se relee el registro de esta pantalla, o <c>null</c> si no es una ficha.</summary>
    public AssistantScreenRecord? Record { get; init; }

    /// <summary>Las claves de los artículos de ayuda que explican esta pantalla.</summary>
    public IReadOnlyList<string> HelpTopics { get; init; } = [];
}
