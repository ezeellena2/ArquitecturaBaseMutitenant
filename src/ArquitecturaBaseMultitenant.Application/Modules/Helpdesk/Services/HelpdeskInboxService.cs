using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Los turnos repetidos o tardíos no revierten una publicación posterior.</summary>
internal sealed class HelpdeskInboxService(IHelpdeskInboxRepository repository, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<HelpdeskInboxService> logger) : IHelpdeskInboxService
{
    public Task<Result> PublishAsync(Guid requestId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskPublishInbox", async () =>
            await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                var current = await repository.LockAsync(requestId, token);
                var request = await repository.ReadRequestAsync(requestId, token);
                if (request is null) return Result.Success();
                if (current is null) repository.Add(HelpdeskTicket.From(request));
                else current.Apply(request);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));
}
