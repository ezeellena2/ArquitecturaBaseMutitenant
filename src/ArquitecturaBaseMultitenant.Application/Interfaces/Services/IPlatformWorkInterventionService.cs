using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Las únicas intervenciones sobre un caso. Ninguna reenvía, reordena ni frena una cola.</summary>
public interface IPlatformWorkInterventionService
{
    Task<Result<WorkCaseFollowUpResponse>> TakeAsync(string? scope, string caseRef, FollowWorkCaseRequest request, CancellationToken ct);
    Task<Result<WorkCaseFollowUpResponse>> ReleaseAsync(string? scope, string caseRef, FollowWorkCaseRequest request, CancellationToken ct);
    Task<Result<WorkCaseFollowUpResponse>> ReconcileAsync(string? scope, string caseRef, ReconcileWorkCaseRequest request, CancellationToken ct);
    Task<Result<WorkCaseRecoveryPreviewResponse>> PreviewRecoveryAsync(string? scope, string caseRef, CancellationToken ct);
    Task<Result<WorkCaseRecoveryResponse>> RecoverAsync(string? scope, string caseRef, RecoverWorkCaseRequest request, CancellationToken ct);
}
