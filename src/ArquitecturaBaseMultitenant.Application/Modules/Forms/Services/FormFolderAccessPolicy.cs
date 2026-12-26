using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Quién usa las carpetas y qué abre cada uno (CM5). La comparten el servicio de la pantalla y las lecturas del Asistente y de MCP: un
/// permiso nuevo se suma acá y llega a los tres.
/// </summary>
internal static class FormFolderAccessPolicy
{
    /// <summary>Con cualquiera de estos hay menú de carpetas.</summary>
    internal static readonly string[] MenuPermissions =
    [
        Permissions.Forms.Manage,
        Permissions.Forms.Read,
        Permissions.Forms.RecordsRead,
        Permissions.Forms.RecordsCreate,
        Permissions.Forms.ApprovalsDecide,
    ];

    /// <summary>Los filtros y los destinos suman a quien trabaja con catálogos, que no tiene menú.</summary>
    internal static readonly string[] OptionPermissions =
    [
        .. MenuPermissions,
        Permissions.Forms.CatalogsRead,
        Permissions.Forms.CatalogsManage,
    ];

    internal static bool CanUseMenu(IReadOnlySet<string> granted) => MenuPermissions.Any(permission => granted.Contains(permission));

    /// <summary>La pantalla que le sirve a esa persona: primero las respuestas, después lo que le toca decidir, la carga y el diseño.</summary>
    internal static FormFolderOpenTarget ResolveOpenTarget(FormAudience audience, bool hasPendingApproval, FormFolderMenuVisibility visibility)
    {
        if (visibility.CanReadRecords) return FormFolderOpenTarget.Records;
        if (visibility.CanDecideApprovals && hasPendingApproval) return FormFolderOpenTarget.Approvals;
        if (CanAddRecord(audience, visibility)) return FormFolderOpenTarget.Entry;
        return FormFolderOpenTarget.Design;
    }

    /// <summary>Uno solo para clientes no se carga desde la app.</summary>
    internal static bool CanAddRecord(FormAudience audience, FormFolderMenuVisibility visibility) =>
        visibility.CanCreateRecords && audience is FormAudience.Employees or FormAudience.Both;
}
