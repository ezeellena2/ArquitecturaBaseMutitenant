using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

/// <summary>
/// Sin un canal externo instalado, permite diseñar borradores y rechaza las operaciones de publicación y vista previa como no disponibles.
/// Sin canal no hay envíos abiertos ni Flows que retirar: el retiro es una lista vacía.
/// </summary>
internal sealed class DisabledStructuredFormChannel : IStructuredFormChannel
{
    private const string UnavailableCode = "StructuredData.Channel.Unavailable";
    private static readonly Error UnavailableError = Error.ServiceUnavailable(UnavailableCode, "Structured channel is not available.");
    private static readonly StructuredPublicationResult FailedPublication =
        new(StructuredPublicationState.Failed, RequiresReview: false, FlowName: null, ErrorCode: UnavailableCode, Issues: []);

    public bool IsAvailable => false;

    public Task<bool> HasConnectedNumberAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(false);
    }

    public Task<bool> HasAccountWithoutFlowAsync(Guid versionId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(false);
    }

    public StructuredFormCheck Check(StructuredFormVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return StructuredFormCheck.Valid;
    }

    public Task<StructuredPublicationResult> PublishAsync(StructuredPublicationRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(FailedPublication);
    }

    public Task<StructuredPublicationResult> GetPublicationAsync(Guid publicationId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(FailedPublication);
    }

    public Task StageDiscardAsync(Guid publicationId, CancellationToken ct) => Task.CompletedTask;

    public Task<Result> ResolvePublicationAsync(Guid publicationId, bool published, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result.Failure(UnavailableError));
    }

    public Task<Result<StructuredPreview>> GetPreviewAsync(StructuredPreviewRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result.Failure<StructuredPreview>(UnavailableError));
    }

    public Task<IReadOnlyList<StructuredRetirementState>> GetRetirementAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(versionIds);
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<StructuredRetirementState>>([]);
    }

    public Task ScheduleRetirementCheckAsync(Guid definitionId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}
