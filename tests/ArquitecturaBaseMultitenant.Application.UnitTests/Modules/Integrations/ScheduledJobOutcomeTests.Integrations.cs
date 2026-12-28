using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.BackgroundJobs;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.BackgroundJobs;

public sealed partial class ScheduledJobOutcomeTests
{
    [Fact]
    public async Task A_failed_feedback_purge_does_not_prevent_cleaning_the_other_organizations()
    {
        Guid[] ids = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        var calls = 0;
        await using var services = Services().AddSingleton(InterfaceStub.Of<IIntegrationFeedbackRetentionService>(new()
        {
            [nameof(IIntegrationFeedbackRetentionService.ListOrganizationIdsAsync)] = _ => Task.FromResult<IReadOnlyList<Guid>>(ids),
            [nameof(IIntegrationFeedbackRetentionService.PurgeExpiredAsync)] = _ =>
                ++calls == 2 ? Failure<int>() : Task.FromResult(Result.Success(3)),
        })).BuildServiceProvider();

        AssertPartial(await ActivatorUtilities.CreateInstance<IntegrationFeedbackRetentionJob>(services).RunAsync(Ct), 6);
        Assert.Equal(3, calls);
    }
}
