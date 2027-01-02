using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>
/// Una fila del listado «Formularios» (E14 y E15, decisión 79), con las preguntas del borrador, el último cambio, la versión activa,
/// el resumen de la última publicación y, con <c>formrecords.read</c>, la cantidad de respuestas y la última recibida. El ciclo de vida
/// (E17): <see cref="DeactivatedAtUtc"/> si está dado de baja, <see cref="HasRecords"/> (<c>LastRecordNumber &gt; 0</c>), los envíos
/// abiertos de uno publicado o dado de baja (<c>null</c> en un borrador) y el retiro de WhatsApp de uno dado de baja.
/// </summary>
public sealed record FormSummaryResponse(Guid Id, string Name, string Prefix, FormAudience Audience, FormStatus Status,
    int QuestionCount, DateTime UpdatedAtUtc, int? ActiveVersionNumber, DateTime? PublishedAtUtc,
    FormSummaryPublicationResponse? Publication, int? RecordCount, FormLastRecordSummaryResponse? LastRecord,
    DateTime? DeactivatedAtUtc, bool HasRecords, int? OpenSends, FormRetirementResponse? Retirement)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Icon { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IconEditingEnabled { get; init; }

    public bool CanLoad { get; init; }
    public bool AppOnly { get; init; }
    public bool WhatsAppConnected { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Pending { get; init; }

    public IReadOnlyList<FormFolderBadge> Folders { get; init; } = [];
    public int FolderCount { get; init; }

    public override string ToString() => nameof(FormSummaryResponse);
}

/// <summary>La última respuesta recibida de un formulario (<c>Number = LastRecordNumber</c>, E15, precisión 3).</summary>
public sealed record FormLastRecordSummaryResponse(Guid Id, string DisplayNumber, DateTime SubmittedAtUtc)
{
    public override string ToString() => nameof(FormLastRecordSummaryResponse);
}

/// <summary>
/// Una fila de <c>GET /api/organization/forms/overview</c> para quien tiene <c>formrecords.read</c> sin <c>forms.read</c> (E15, 79):
/// solo formularios publicados, con el nombre de su versión activa. <see cref="DeactivatedAtUtc"/>, si está dado de baja (E17).
/// </summary>
public sealed record FormOverviewResponse(Guid Id, string Name, string Prefix, int RecordCount,
    FormLastRecordSummaryResponse? LastRecord, DateTime? DeactivatedAtUtc = null)
{
    public bool CanLoad { get; init; }
    public bool AppOnly { get; init; }
    public bool WhatsAppConnected { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Pending { get; init; }

    public IReadOnlyList<FormFolderBadge> Folders { get; init; } = [];
    public int FolderCount { get; init; }

    public override string ToString() => nameof(FormOverviewResponse);
}

/// <summary>El estado y el número de versión de la última publicación del formulario en la fila del listado.</summary>
public sealed record FormSummaryPublicationResponse(FormPublicationState State, int VersionNumber);

/// <summary>
/// El resumen del listado (E14, decisión 262): <see cref="All"/>, los activos, y <see cref="Deactivated"/>, los dados de baja
/// («4 activos · 1 dado de baja», E17).
/// </summary>
public sealed record FormFilterCountsResponse(int All, int Deactivated);
