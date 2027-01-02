using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Topes visibles al pedir ayuda, sin exponer la configuración del proveedor.</summary>
public sealed record HelpdeskLimitsResponse(int RequestsPerHour, int MaxCaptures, int MaxCaptureMegabytes,
    IReadOnlyList<string> CaptureTypes, bool StorageAvailable, HelpdeskVideoLimitsResponse? Video = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Classifies { get; init; }
}

public sealed record HelpdeskSettingsResponse(int RequestsPerHour, int MaxCaptures, int MaxCaptureMegabytes,
    int ClosedRetentionDays, int InactiveRetentionDays, uint Version,
    int ConfirmationDays = HelpdeskSettingsLimits.DefaultConfirmationDays,
    int DailyIncidentLimit = HelpdeskSettingsLimits.DefaultDailyIncidentLimit,
    int VideoMaxBytes = HelpdeskSettingsLimits.DefaultVideoMaxBytes,
    int VideoMaxDurationSeconds = HelpdeskSettingsLimits.DefaultVideoMaxDurationSeconds,
    int VideoGrantsPerHour = HelpdeskSettingsLimits.DefaultVideoGrantsPerHour)
{
    /// <summary>Los topes de una instalación que nadie cambió todavía, con la versión cero que espera el primer guardado.</summary>
    internal static HelpdeskSettingsResponse Defaults { get; } = new(HelpdeskSettingsLimits.DefaultRequestsPerHour,
        HelpdeskSettingsLimits.DefaultCaptures, HelpdeskSettingsLimits.DefaultCaptureMegabytes,
        HelpdeskSettingsLimits.DefaultClosedRetentionDays, HelpdeskSettingsLimits.DefaultInactiveRetentionDays, 0);

    /// <summary>Si falta FFmpeg, los topes de video se guardan pero nadie puede adjuntar uno.</summary>
    public VideoToolStatus VideoTools { get; init; }
    public string? ClassificationCurrency { get; init; }
    public Money? DailyClassificationBudget { get; init; }
    public Money? MonthlyClassificationBudget { get; init; }
    /// <summary>Con los dos presupuestos cargados, por qué Jira no puede recibir la sugerencia. Ausente si puede.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HelpdeskClassificationIssue? ClassificationIssue { get; init; }
}

public sealed record HelpdeskCreatedResponse(Guid Id, string Title, HelpdeskRequestStatus Status)
{
    public override string ToString() => nameof(HelpdeskCreatedResponse);
}

/// <summary>El límite solo afecta al contador. El cursor recorre todos los pedidos autorizados.</summary>
public sealed record HelpdeskRequestPageResponse(IReadOnlyList<HelpdeskRequestListItemResponse> Items, string? NextCursor,
    bool HasMore, int TotalCount, bool TotalCapped, int Unseen = 0)
{
    public const int CountLimit = 1_000;

    public override string ToString() => nameof(HelpdeskRequestPageResponse);
}

public sealed record HelpdeskRequestListItemResponse(Guid Id, string? Number, HelpdeskRequestType Type,
    string Title, HelpdeskRequestStatus Status, DateTime StatusChangedAtUtc, DateTime CreatedAtUtc,
    bool IsPrivate, string? RequestedBy, bool Unseen = false)
{
    public HelpdeskFailureSummary? SystemFailure { get; init; }

    public override string ToString() => nameof(HelpdeskRequestListItemResponse);
}

public sealed record HelpdeskCaptureResponse(Guid FileId, int Position, bool IsVideo = false);

public sealed record HelpdeskRequestCapabilities(bool ViewCaptures)
{
    public bool Join { get; init; }
    public bool Reply { get; init; }
    public bool Confirm { get; init; }
    public bool Delete { get; init; }
    public bool Refresh { get; init; }
}

public sealed record HelpdeskRequestDetailResponse(HelpdeskRequestListItemResponse Request, string Description,
    HelpdeskRequestOrigin Origin, string? Screen, IReadOnlyList<HelpdeskCaptureResponse> Captures,
    HelpdeskRequestCapabilities Can)
{
    public uint Version { get; init; }
    public Guid? Resolution { get; init; }
    public DateTime? ConfirmUntilUtc { get; init; }

    public override string ToString() => nameof(HelpdeskRequestDetailResponse);
}

/// <summary>Datos exclusivos del detalle auditado. La ficha de Organización nunca contiene el destino del proveedor.</summary>
public sealed record PlatformHelpdeskRequestDetailResponse(HelpdeskRequestListItemResponse Request, string Description,
    HelpdeskRequestOrigin Origin, string? Screen, IReadOnlyList<HelpdeskCaptureResponse> Captures,
    HelpdeskRequestCapabilities Can, string OrganizationName, HelpdeskDeliveryState DeliveryState, string? JiraLink)
{
    public override string ToString() => nameof(PlatformHelpdeskRequestDetailResponse);
}

public sealed record PlatformHelpdeskRequestResponse(Guid Id, Guid OrganizationId, string OrganizationName,
    string Title, HelpdeskRequestType Type, HelpdeskRequestStatus Status, string? Number,
    DateTime ReceivedAtUtc, bool IsPrivate, HelpdeskDeliveryState DeliveryState, string? JiraLink)
{
    // Fecha del último estado que puede informar el Asistente, sin ampliar la respuesta HTTP.
    [JsonIgnore]
    public DateTime StatusChangedAtUtc { get; init; }

    public override string ToString() => nameof(PlatformHelpdeskRequestResponse);
}

public sealed record PlatformHelpdeskRequestsResponse(IReadOnlyList<PlatformHelpdeskRequestResponse> Items,
    string? NextCursor, bool HasMore, int TotalCount, bool TotalCapped);

public sealed record PlatformHelpdeskPageResponse(PlatformHelpdeskRequestsResponse Requests,
    int OpenCount, int PendingDeliveryCount, bool OpenCapped, bool PendingDeliveryCapped);
