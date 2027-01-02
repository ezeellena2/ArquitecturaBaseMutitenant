using System.ComponentModel.DataAnnotations;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Models.Notifications;

/// <summary>
/// La campana de quien mira, en los tres accesos: hasta 50 avisos, primero lo que espera su atención y después las novedades, del más
/// nuevo al más viejo. Lo que espera se arma al leer, desde las fuentes de cada área; las novedades salen del historial. <c>Unread</c> es el número de la campana:
/// cuántos de <c>Items</c> están sin leer.
/// </summary>
public sealed record NotificationListResponse(
    [property: MaxLength(NotificationListResponse.Limit)] IReadOnlyList<NotificationItem> Items, int Unread)
{
    public const int Limit = 50;

    [MaxLength(Limit)]
    public IReadOnlyList<string> Missing { get; init; } = [];
}

/// <summary>
/// Un aviso. <c>Id</c> es estable y sale de la fuente. Vuelve a contar si cambia de id o si pasó algo después de leerlo. <c>Kind</c> es una clave abierta que suma cada área; el front anterior arma el texto con <c>Kind</c> y <c>Params</c>, en el
/// idioma de quien mira. <c>Link</c> es la ruta del front donde se resuelve. La fuente lo entrega sin leer y el servicio marca
/// <c>Read</c>, salvo en una novedad, que ya lo trae.
/// </summary>
public sealed record NotificationItem([property: MaxLength(NotificationItem.IdMaxLength)] string Id, string Kind,
    IReadOnlyDictionary<string, string> Params, DateTime OccurredAtUtc, string Link, bool Read)
{
    public string Text { get; init; } = string.Empty;
    public string Group { get; init; } = Attention;

    public const string Attention = "Attention";
    public const string News = "News";

    public const int IdMaxLength = TextLimits.NotificationId;
}

/// <summary>
/// Quién mira la campana, calculado una sola vez por pedido: su cuenta, su acceso y los permisos de ese acceso (los de la
/// organización en Business, con sus proyecciones; los de Plataforma en Platform; ninguno en Consumer, que tiene implícitos
/// los <c>personal.*</c>). Con Business, también los de cada empresa donde tiene roles. Copia el alcance de
/// <see cref="Home.PendingItemContext"/>.
/// </summary>
public sealed record NotificationContext(Guid UserId, Access Access, IReadOnlyCollection<string> Permissions,
    IReadOnlyDictionary<Guid, IReadOnlyList<string>>? CompanyPermissions = null)
{
    // Copia por fuente. Solo se identifica después de autorizar el acceso y los módulos.
    internal bool Authorized { get; private set; }
    internal void ConfirmAccess() => Authorized = true;

    // Una fuente que junta varias áreas informa cuál no pudo leer sin perder las demás.
    internal List<string> Missing { get; } = [];
    internal void AddMissing(IEnumerable<string> names) => Missing.AddRange(names);

    public bool Can(string permission) => Permissions.Contains(permission, StringComparer.Ordinal);

    /// <summary>Las empresas donde tiene el permiso, siempre en el mismo orden.</summary>
    public IReadOnlyList<Guid> CompaniesWhere(string permission) =>
    [
        .. (CompanyPermissions ?? new Dictionary<Guid, IReadOnlyList<string>>())
            .Where(company => company.Value.Contains(permission, StringComparer.Ordinal))
            .Select(company => company.Key)
            .Order(),
    ];
}
