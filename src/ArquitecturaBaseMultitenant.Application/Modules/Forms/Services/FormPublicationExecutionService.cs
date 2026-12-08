using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Consume <see cref="ExecuteFormPublication"/> desde la cola dedicada <c>forms</c> y delega la ejecución al puerto
/// <see cref="IFormPublicationRunner"/> cuando <see cref="FormsOptions.PublicationWorkerEnabled"/> está activo.
/// </summary>
internal sealed class FormPublicationExecutionService(
    IFormPublicationRunner runner,
    IOptions<FormsOptions> options,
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
}
