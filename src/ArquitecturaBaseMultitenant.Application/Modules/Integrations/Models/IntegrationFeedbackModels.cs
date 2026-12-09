using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;

public sealed record SubmitIntegrationFeedbackRequest(IntegrationFeedbackKind? Kind, string? Tool,
    string? Detail, string? TraceId)
{
    public override string ToString() => nameof(SubmitIntegrationFeedbackRequest);
}

public sealed record ListIntegrationFeedbackRequest : PagedRequest;

public sealed record IntegrationFeedbackRow(Guid Id, IntegrationFeedbackKind Kind, string? Tool,
    string Detail, string? TraceId, DateTime CreatedAtUtc)
{
    public override string ToString() => nameof(IntegrationFeedbackRow);
}
