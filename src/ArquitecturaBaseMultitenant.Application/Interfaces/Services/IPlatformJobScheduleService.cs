using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Cambiar el horario de un trabajo y correrlo a pedido son dos acciones separadas: guardar no ejecuta.</summary>
public interface IPlatformJobScheduleService : IQueuedMessageConsumer<ApplyScheduledJobs>
{
    Task<Result<NextScheduledRunsResponse>> PreviewAsync(string id, JobScheduleInput schedule, CancellationToken ct);
    Task<Result<ScheduledJobPolicyResponse>> UpdateAsync(string id, UpdateScheduledJobRequest request, CancellationToken ct);
    Task<Result<ScheduledJobRunAcceptedResponse>> RunAsync(string id, RunScheduledJobRequest request, CancellationToken ct);
}
