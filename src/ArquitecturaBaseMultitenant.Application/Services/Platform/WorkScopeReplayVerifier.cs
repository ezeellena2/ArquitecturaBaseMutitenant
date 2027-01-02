using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>
/// Repetir la apertura devuelve la misma consulta, con su vencimiento original y sin otro evento. La referencia firmada se vuelve a armar: nunca
/// se guarda en la tabla de idempotencia.
/// </summary>
internal sealed class WorkScopeReplayVerifier(IWorkCaseFollowUpRepository openings, WorkCaseScopeVerifier seals) : IDurableIdempotencyContributor
{
    internal const string OpeningKind = "platform.work-scope";

    public string Kind => OpeningKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken cancellationToken)
    {
        if (await openings.FindOpeningAsync(targetId, cancellationToken) is not { } opened) return WorkCaseErrors.NotFound;
        var response = seals.Issue(opened.EventId, opened.OperatorId, opened.TenantId, opened.OpenedAtUtc);
        return seals.Open(response.Scope) is null ? WorkCaseErrors.NotFound
            : IdempotentReplayResponse.Json(Kind, targetId, 200, response);
    }
}
