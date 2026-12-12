using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>El estado de un formulario en el listado «Formularios» (E14, §5): publicado si tiene una versión activa, borrador si no.</summary>
public enum FormStatus
{
    Published,
    Draft,
}

/// <summary>
/// El filtro de estado del listado «Formularios» (E14, §5): <see cref="All"/> son los activos, publicados o en borrador, y
/// <see cref="Deactivated"/>, los dados de baja (E17).
/// </summary>
public enum FormStatusFilter
{
    All,
    Published,
    Drafts,
    Deactivated,
    [JsonStringEnumMemberName("pendingApproval")]
    PendingApproval,
}

/// <summary>
/// El filtro de estado de <c>GET /api/organization/forms/overview</c> (E17): los activos por omisión, o los dados de baja.
/// </summary>
public enum FormOverviewStatusFilter
{
    Active,
    Deactivated,
    [JsonStringEnumMemberName("pendingApproval")]
    PendingApproval,
}

/// <summary>Qué cambió en una pregunta del borrador respecto de la versión activa (E14, §5).</summary>
public enum FormPublicationChangeKind
{
    Added,
    Changed,
    Removed,
    [JsonStringEnumMemberName("movedToBlock")]
    MovedToBlock,
}

/// <summary>Lo que decide una persona sobre una publicación en <c>NeedsReview</c> («Salió» o «No salió», E14, decisión 175).</summary>
public enum FormPublicationResolutionOutcome
{
    Published,
    NotPublished,
}

/// <summary>Rango relativo de fecha de recepción de respuestas, resuelto en la zona horaria de quien consulta (E15, precisión 8).</summary>
public enum FormRecordReceivedPreset
{
    Today,
    Last7Days,
    ThisMonth,
}

/// <summary>Qué columnas incluye la exportación de respuestas a Excel (E15).</summary>
public enum FormRecordExportColumns
{
    All,
    Visible,
}

/// <summary>Agrupación temporal de las tarjetas del tablero de respuestas (E15).</summary>
public enum FormDashboardPeriod
{
    Day,
    Week,
    Month,
}
