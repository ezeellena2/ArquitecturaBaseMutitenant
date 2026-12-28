using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Retention;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.BackgroundJobs;

public sealed partial class ScheduledJobOutcomeTests
{
    [Fact]
    public async Task A_failed_document_batch_does_not_hide_the_other_documents()
    {
        Guid[] ids = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        var calls = 0;
        await using var services = Services()
            .AddSingleton(InterfaceStub.Of<ITenantReader>(new()
            {
                [nameof(ITenantReader.FindByIdAsync)] = args =>
                    Task.FromResult<TenantRow?>(new TenantRow((Guid)args[0]!, TenantKind.Business, TenantStatus.Active, "Test")),
            }))
            .AddSingleton(InterfaceStub.Of<IFormDocumentRetentionRepository>(new()
            {
                [nameof(IFormDocumentRetentionRepository.ListDueTenantIdsAsync)] = _ => Task.FromResult<IReadOnlyList<Guid>>(ids),
            }))
            .AddSingleton(InterfaceStub.Of<IFormDocumentRetentionService>(new()
            {
                [nameof(IFormDocumentRetentionService.ProcessBatchAsync)] = _ =>
                    ++calls == 2 ? Failure<int>() : Task.FromResult(Result.Success(calls <= 3 ? 1 : 0)),
            })).BuildServiceProvider();

        AssertPartial(await ActivatorUtilities.CreateInstance<FormDocumentRetentionJob>(services).RunAsync(Ct), 2);
        Assert.Equal(5, calls);
    }
}
