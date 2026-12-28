using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Home;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>
/// Lo que hay que seguir teniendo para ver algo que la respuesta ya consultó: los permisos y el módulo de su lectura o su reporte, y
/// las empresas de donde salió. Se vuelve a mirar antes de guardar o entregar lo que se escribió con eso. Vive en memoria mientras se
/// arma la respuesta: las <see cref="AssistantStoredReplyContext.Queries"/> guardadas no dicen la empresa y descartan sin avisar.
/// </summary>
/// <param name="Permissions">Los permisos que pide, todos a la vez.</param>
/// <param name="AnyOfPermissions">Los alternativos: alcanza con uno; vacío si no hay.</param>
/// <param name="Module">El módulo que lo prende, o <c>null</c> en el núcleo.</param>
/// <param name="CompanyIds">La empresa que nombró o las que sumó; vacío si ninguna, y <c>null</c> si sumó toda la organización.</param>
public sealed record AssistantReadRequirement(IReadOnlyList<string> Permissions, IReadOnlyList<string> AnyOfPermissions, string? Module,
    IReadOnlySet<Guid>? CompanyIds)
{
    internal IReadOnlyList<PendingItem> PendingItems { get; init; } = [];

    /// <summary>El de una lectura o un reporte del catálogo; <c>null</c> si no pide nada que se le pueda quitar a quien pregunta.</summary>
    internal static AssistantReadRequirement? Of(ReadCapability capability, IReadOnlySet<Guid>? companyIds,
        CapabilityAssistantProjection? projection = null)
    {
        var anyOf = capability.AnyOfPermissions ?? [];
        var pending = projection?.PendingItems ?? [];
        return capability.Permissions.Count == 0 && anyOf.Count == 0 && capability.Module is null && pending.Count == 0
            ? null : new(capability.Permissions, anyOf, capability.Module, companyIds) { PendingItems = pending };
    }

    internal bool IsMet(Func<string, bool> holds) =>
        Permissions.All(holds) && (AnyOfPermissions.Count == 0 || AnyOfPermissions.Any(holds));
}
