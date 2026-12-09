using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Observability;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

internal sealed class IntegrationFeedbackService(IIntegrationFeedbackReader reader, IIntegrationFeedbackRepository repository,
    IntegrationCredentialScopeGuard scope, ICurrentUser currentUser, IFeatureService features,
    IIntegrationFeedbackMetrics metrics, IRequestValidator validator, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<IntegrationFeedbackService> logger) : IIntegrationFeedbackService
{
    public Task<Result> SubmitAsync(SubmitIntegrationFeedbackRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunQuietAsync(logger, clock, "SubmitIntegrationFeedback", async () =>
        {
            if (currentUser.Access != Access.Business || currentUser.IntegrationCredentialId is not { } credentialId)
                return IntegrationCredentialErrors.Invalid;
            var cleaned = request with
            {
                Detail = TextNormalizer.Clean(request.Detail),
                Tool = TextNormalizer.Clean(request.Tool),
                TraceId = TextNormalizer.Clean(request.TraceId),
            };
            if (await validator.ValidateAsync(cleaned, cancellationToken) is { } invalid) return invalid;
            if (!await features.IsEnabledAsync(IntegrationsFeature.Key, cancellationToken))
                return IntegrationCredentialErrors.NotFound;
            var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                if (!await repository.LockActiveCredentialAsync(credentialId, nowUtc, ct))
                    return Result.Failure(IntegrationCredentialErrors.Invalid);
                repository.Add(IntegrationFeedback.Create(credentialId, cleaned.Kind!.Value, cleaned.Tool,
                    cleaned.Detail!, cleaned.TraceId, nowUtc));
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken);
            if (saved.IsSuccess) metrics.Received(cleaned.Kind!.Value, cleaned.Tool);
            return saved;
        });

    public Task<Result<PagedResult<IntegrationFeedbackRow>>> ListAsync(Guid credentialId,
        ListIntegrationFeedbackRequest request, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PagedResult<IntegrationFeedbackRow>>(logger, clock, "ListIntegrationFeedback", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;
            var entered = await scope.EnterForReadAsync(null, manages: true, cancellationToken);
            if (entered.IsFailure) return entered.Error;
            if (!await reader.ExistsCredentialAsync(credentialId, cancellationToken))
                return IntegrationCredentialErrors.NotFound;
            return await reader.ListAsync(credentialId, request, cancellationToken);
        });
}
