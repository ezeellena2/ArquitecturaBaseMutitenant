using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantChannelWorkFinalizer(AssistantUsageWriter usage)
{
    internal async Task<Result> FinishAsync(AssistantTurnWork work, AssistantFinancialBinding binding,
        AssistantChannelProviderResponse response, bool succeeded, CancellationToken ct, bool authoring = false)
    {
        if (work.IsTerminal) return AssistantErrors.ProviderUnavailable;
        if (response.Usage is { } counts)
        {
            var recorded = await usage.RecordUsageAsync(binding, work.Id, 1, counts, ct, authoring);
            if (recorded.IsFailure) return recorded;
        }
        var done = await usage.CompleteAsync(binding, work.Id, ct);
        if (done.IsFailure) return done;
        work.EndCall();
        work.Finish(succeeded ? "Complete" : "Failed");
        return Result.Success();
    }
}
