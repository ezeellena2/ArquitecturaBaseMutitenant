using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Models.Help;

/// <summary>Un artículo del catálogo sin su texto. Decide quién lo puede leer, así todos los canales filtran igual.</summary>
public sealed record HelpArticleMetadata(string TopicKey, string RouteKey, IReadOnlyList<Access> Accesses,
    string? Permission, string? Module)
{
    /// <summary>Una guía de la cuenta solo se ofrece en los canales habilitados para esa persona.</summary>
    public CapabilityExposure Exposure { get; init; } = CapabilityExposure.Organization;

    /// <summary>La guía puede ofrecer la pantalla declarada como origen de la respuesta.</summary>
    public bool OpenScreen { get; init; }

    /// <summary>Permisos alternativos de un tema que usan varias pantallas: además de <see cref="Permission"/>, alcanza con uno.</summary>
    public IReadOnlyList<string> AnyOfPermissions { get; init; } = [];

    /// <summary>El título en cada idioma, para listar los temas sin leer sus textos.</summary>
    public required IReadOnlyDictionary<string, string> Titles { get; init; }

    /// <summary>Las combinaciones de permisos que alcanzan: con todos los de una, se lee.</summary>
    public IReadOnlyList<IReadOnlyList<string>> PermissionChoices
    {
        get
        {
            string[] always = Permission is null ? [] : [Permission];
            return AnyOfPermissions.Count == 0 ? [always]
                : [.. AnyOfPermissions.Select(alternative => always.Append(alternative).ToArray())];
        }
    }

    /// <summary>Si lo lee quien entra con ese acceso, esos permisos y esos módulos prendidos.</summary>
    public bool IsVisibleTo(Access access, IReadOnlyCollection<string> permissions, IReadOnlyCollection<string> modules,
        CapabilityChannel channel) =>
        Accesses.Contains(access) && Exposure.Allows(channel, access)
        && (Module is null || modules.Contains(Module, StringComparer.Ordinal))
        && PermissionChoices.Any(choice => choice.All(permission => permissions.Contains(permission, StringComparer.Ordinal)));
}

public sealed record HelpArticleRequest(string? TopicKey, string? Search);
public sealed record HelpArticleContext(Access Access, string Language, IReadOnlyList<string> AllowedRoutes,
    IReadOnlyList<string> Permissions, IReadOnlyList<string> Modules)
{
    public CapabilityChannel Channel { get; init; } = CapabilityChannel.Assistant;
}
public sealed record HelpArticleDocument(string TopicKey, string RouteKey, string Title, string Text);
