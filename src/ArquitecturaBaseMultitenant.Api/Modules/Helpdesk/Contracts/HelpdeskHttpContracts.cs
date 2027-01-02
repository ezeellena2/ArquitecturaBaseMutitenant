using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;

/// <summary>Filtro de la bandeja. Open reúne los pedidos recibidos y en curso.</summary>
public enum HelpdeskStatusFilter { Open, Received, InProgress, Resolved, Deleted }

public sealed record OwnHelpdeskRequestsHttpQuery(string? Search, HelpdeskRequestType? Type, HelpdeskStatusFilter? Status,
    DateTime? CreatedFromUtc, DateTime? CreatedToUtc, string? After, int? Limit, bool? OnlyUnseen = null,
    HelpdeskRequestStatus[]? Statuses = null, string? Sort = null)
{
    public override string ToString() => nameof(OwnHelpdeskRequestsHttpQuery);
}

public sealed record HelpdeskRequestsHttpQuery(string? Search, HelpdeskRequestType? Type, HelpdeskStatusFilter? Status,
    DateTime? CreatedFromUtc, DateTime? CreatedToUtc, string? After, int? Limit, Guid? RequestedByUserId,
    HelpdeskRequestStatus[]? Statuses = null, string? Sort = null)
{
    public override string ToString() => nameof(HelpdeskRequestsHttpQuery);
}

public sealed record PlatformHelpdeskRequestsHttpQuery(string? Search, HelpdeskRequestType? Type, HelpdeskStatusFilter? Status,
    DateTime? CreatedFromUtc, DateTime? CreatedToUtc, string? Sort, string? After, int? Limit,
    Guid? OrganizationId, HelpdeskDeliveryState? DeliveryState, HelpdeskRequestStatus[]? Statuses = null)
{
    public override string ToString() => nameof(PlatformHelpdeskRequestsHttpQuery);
}

public sealed record CreateHelpdeskRequestHttpRequest(HelpdeskRequestType? Type, string? Title, string? Description,
    HelpdeskVisibility? Visibility, string? Screen, string? ScreenPath, string? LastTraceId,
    [FromForm(Name = "files[]")] IFormFile[]? Files, Guid? VideoGrantId = null)
{
    public override string ToString() => nameof(CreateHelpdeskRequestHttpRequest);
}

public sealed record UpdateHelpdeskSettingsHttpRequest(int? RequestsPerHour, int? MaxCaptures, int? MaxCaptureMegabytes,
    int? ClosedRetentionDays, int? InactiveRetentionDays, uint? Version, string? Reason, int? ConfirmationDays = null,
    int? DailyIncidentLimit = null, int? VideoMaxBytes = null, int? VideoMaxDurationSeconds = null,
    int? VideoGrantsPerHour = null, Money? DailyClassificationBudget = null, Money? MonthlyClassificationBudget = null)
{
    public override string ToString() => nameof(UpdateHelpdeskSettingsHttpRequest);
}
