using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Consume <see cref="ExecuteFormPublication"/> desde la cola dedicada <c>forms</c> cuando
/// <see cref="FormsOptions.PublicationWorkerEnabled"/> está activo y reencola publicaciones listas de más de un minuto.
/// </summary>
internal sealed class FormPublicationExecutionService(
    IFormPublicationRunner runner,
    IOptions<FormsOptions> options,
    IUnitOfWork unitOfWork,
    IMessageQueue messageQueue,
    TimeProvider clock,
    ILogger<FormPublicationExecutionService> logger) : IFormPublicationExecutionService
{
    public Task<Result> ConsumeAsync(ExecuteFormPublication message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "ExecuteFormPublication", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            if (!options.Value.PublicationWorkerEnabled)
            {
                return Result.Success();
            }

            await runner.RunAsync(message.PublicationId, cancellationToken);
            return Result.Success();
        });

    public Task<Result> EnqueueRescueAsync(IReadOnlyList<Guid> publicationIds, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "EnqueueFormPublicationRescue", () =>
        {
            ArgumentNullException.ThrowIfNull(publicationIds);
            if (publicationIds.Count == 0)
            {
                return Task.FromResult(Result.Success());
            }

            return unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                foreach (var id in publicationIds)
                {
                    await messageQueue.SendAsync(new ExecuteFormPublication(id), ct);
                }

                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken);
        });
}
