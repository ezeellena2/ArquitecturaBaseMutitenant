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
    internal CapabilityReadCheck? Recheck { get; init; }
    /// <summary>La huella de lo que se leyó, para repetir la consulta al entregar por un canal en otro proceso.</summary>
    internal AssistantReadProof? Proof { get; init; }
    internal bool ExternalText { get; init; }
    internal IReadOnlyList<PendingItem> PendingItems { get; init; } = [];
    internal IReadOnlyList<string> AlsoRequires { get; init; } = [];
    internal IReadOnlyList<string> Modules => Module is null ? AlsoRequires : [Module, .. AlsoRequires];

    /// <summary>Requisitos de una lectura o un reporte. También se conserva el origen externo aunque no exija permisos adicionales.</summary>
    internal static AssistantReadRequirement? Of(ReadCapability capability, IReadOnlySet<Guid>? companyIds,
        CapabilityAssistantProjection? projection = null)
    {
        var anyOf = capability.AnyOfPermissions ?? [];
        var pending = projection?.PendingItems ?? [];
        return capability.Permissions.Count == 0 && anyOf.Count == 0 && capability.Modules.Count == 0 && pending.Count == 0
            && projection?.Recheck is null && capability.ExternalText.Count == 0
            ? null : new(capability.Permissions, anyOf, capability.Module, companyIds)
            {
                Recheck = projection?.Recheck,
                ExternalText = capability.ExternalText.Count > 0,
                PendingItems = pending,
                AlsoRequires = capability.AlsoRequires,
            };
    }

    internal bool IsMet(Func<string, bool> holds) =>
        Permissions.All(holds) && (AnyOfPermissions.Count == 0 || AnyOfPermissions.Any(holds));
}
