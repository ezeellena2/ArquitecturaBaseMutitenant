using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantOperationsService(IAssistantOperationsReader reader, AssistantOperationsWriter writer,
    IRequestValidator validator, IUnitOfWork unitOfWork, ILogger<AssistantOperationsService> logger, TimeProvider clock)
    : IAssistantOperationsService
{
    public Task<Result<AssistantOperationsResponse>> GetAsync(CancellationToken ct) =>
        OperationLog.RunAsync<AssistantOperationsResponse>(logger, clock, "AssistantOperationsGet", async () => await DescribeAsync(ct));

    public Task<Result<AssistantOperationsResponse>> UpdateAsync(UpdateAssistantOperationsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<AssistantOperationsResponse>(logger, clock, "AssistantOperationsUpdate", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var result = await unitOfWork.ExecuteInTransactionAsync(token => writer.UpdateAsync(request, token), CommitPolicy.OnSuccess, ct);
            if (result.IsFailure) return result.Error;
            reader.Invalidate();
            return await DescribeAsync(ct);
        });

    private async Task<AssistantOperationsResponse> DescribeAsync(CancellationToken ct) =>
        await reader.ReadAsync(ct) with { IsSpeechKeyUnreadable = await reader.IsSpeechKeyUnreadableAsync(ct) };
}
