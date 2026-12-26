using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormRetirementSignalTests
{
    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    public async Task Terminal_failure_signals_once_even_after_a_duplicate_delivery(bool recovery, bool permitted, bool resuming)
    {
        var clock = new FakeTimeProvider();
        var now = clock.GetUtcNow().UtcDateTime;
        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var form = FormDefinitionState.Create(Guid.NewGuid());
        var publication = FormPublication.Create(form.DefinitionId, Guid.NewGuid(), actorId, now);
        if (resuming) Assert.True(publication.BeginPreparing().IsSuccess);
        var work = FormPublicationWork.Create(publication.Id, tenantId, actorId, "es-AR", "UTC", now);
        var repository = InterfaceStub.Of<IFormPublicationRepository>(new()
        {
            ["FindFormIdByPublicationIdAsync"] = _ => Task.FromResult<Guid?>(form.DefinitionId),
            ["LockStateAsync"] = _ => Task.FromResult(form),
            ["GetByIdAsync"] = _ => Task.FromResult(publication),
            ["ClaimWorkAsync"] = _ => Task.FromResult(work.Claim(now, TimeSpan.FromMinutes(1)) ? work : null),
            ["GetDefinitionSnapshotAsync"] = _ => Task.FromResult<FormDefinition?>(null),
            ["GetVersionAsync"] = _ => Task.FromResult<FormVersion?>(null),
        });
        var tenant = InterfaceStub.Of<ITenantContext>(new() { ["get_RequiredTenantId"] = _ => tenantId });
        var notices = InterfaceStub.Of<ILiveNoticeOutbox>(new() { ["Add"] = _ => null });
        var creator = new FormVersionCreator(null!, null!, null!, null!, tenant, notices, null!, null!);
        var permissions = InterfaceStub.Of<IPermissionService>(new() { ["HasPermissionAsync"] = _ => Task.FromResult(permitted) });
        var policy = new FormPublicationPolicy(null!, null!, null!, null!, null!, null!, permissions, null!);
        var actor = InterfaceStub.Of<ICurrentUser>(new() { ["get_UserId"] = _ => actorId });
        var uow = new FakeUnitOfWork();
        var signals = 0;
        var discards = 0;
        var channel = InterfaceStub.Of<IStructuredFormChannel>(new()
        {
            ["StageDiscardAsync"] = args =>
            {
                Assert.True(uow.InTransaction);
                Assert.Equal(publication.Id, args[0]);
                Assert.Equal(0, signals);
                discards++;
                return Task.CompletedTask;
            },
            ["ScheduleRetirementCheckAsync"] = args =>
            {
                Assert.Equal(form.DefinitionId, args[0]);
                Assert.Equal(1, uow.Transactions);
                Assert.Equal(0, uow.Commits);
                Assert.Equal(FormPublicationState.Failed, publication.State);
                signals++;
                return Task.CompletedTask;
            },
        });
        var service = new FormPublicationService(null!, repository, creator, null!, channel, null!, policy,
            actor, null!, uow, clock, NullLogger<FormPublicationService>.Instance);
        for (var delivery = 0; delivery < 2; delivery++)
        {
            if (recovery) Assert.True((await service.RecoverAsync(publication.Id, TestContext.Current.CancellationToken)).IsSuccess);
            else Assert.Null((await service.ClaimAsync(publication.Id, TestContext.Current.CancellationToken)).Value);
        }
        Assert.True(work.IsTerminal);
        Assert.Equal(resuming ? 1 : 0, discards);
        Assert.Equal(1, signals);
    }
}
