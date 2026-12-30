using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Los hechos retirados, los ya leídos y los de otras membresías quedan fuera antes de agrupar y acotar la campana.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskNoticePersistenceTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_unseen_published_facts_from_the_current_period_survive_the_episode_cut()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Novedades");
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var member = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(owner.UserId, Ct);
        var access = new HelpdeskMemberAccess(tenantId, owner.UserId, member!.PeriodId!.Value, true, true);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var request = HelpdeskRequest.Create(owner.UserId, access.PeriodId, HelpdeskRequestOrigin.Web,
            HelpdeskRequestType.Problem, "Pedido", "Privado", HelpdeskVisibility.Private, now).Value;
        var unit = services.GetRequiredService<IUnitOfWork>();
        Assert.True((await unit.ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IHelpdeskRequestRepository>().Add(request, HelpdeskParticipant.ForAuthor(request));
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.Add(request.RecordFact(HelpdeskFactKind.Reply, "comment:1", now));
            db.Add(request.RecordFact(HelpdeskFactKind.Resolution, "status:1", now.AddSeconds(1)));
            db.Add(request.RecordFact(HelpdeskFactKind.Reopening, "status:2", now.AddSeconds(2)));
            var withdrawn = request.RecordFact(HelpdeskFactKind.Reply, "comment:2", now.AddSeconds(3));
            Assert.True(withdrawn.Withdraw(now.AddSeconds(4)));
            db.Add(withdrawn);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);

        var reader = services.GetRequiredService<IHelpdeskNoticeReader>();
        Assert.Equal([3L, 2L], (await reader.ListUnseenAsync(access, 50, Ct)).Select(row => row.Revision));
        Assert.Equal(3L, Assert.Single(await reader.ListUnseenAsync(access, 1, Ct)).Revision);
        Assert.Empty(await reader.ListUnseenAsync(access with { PeriodId = Guid.CreateVersion7() }, 50, Ct));
        Assert.Empty(await reader.ListUnseenAsync(access with { UserId = Guid.CreateVersion7() }, 50, Ct));
        Assert.Empty(await reader.ListUnseenAsync(access with { TenantId = Guid.CreateVersion7() }, 50, Ct));

        var repository = services.GetRequiredService<IHelpdeskNoticeRepository>();
        Assert.True((await unit.ExecuteInTransactionAsync(async token =>
        {
            var cut = await repository.LockAsync(access, request.Id, token);
            Assert.NotNull(cut);
            Assert.Equal(4, cut.ConversationRevision);
            Assert.True(cut.Participant.MarkSeen(2));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        Assert.Equal(3L, Assert.Single(await reader.ListUnseenAsync(access, 50, Ct)).Revision);
    }
}
