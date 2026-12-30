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

/// <summary>La marca y el contador pertenecen al participante actual. Se cuentan pedidos, no cambios ni episodios.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskOwnUnseenTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static HelpdeskRequestsQuery All => new(null, null, null, null, null, null, 10);

    [Fact]
    public async Task Only_live_facts_above_the_personal_cut_survive_before_search_and_paging()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Mis pedidos");
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var member = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(owner.UserId, Ct);
        var actor = new HelpdeskMemberAccess(tenantId, owner.UserId, member!.PeriodId!.Value, true, true);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var repository = services.GetRequiredService<IHelpdeskRequestRepository>();
        var unit = services.GetRequiredService<IUnitOfWork>();

        HelpdeskRequest Add(string title, HelpdeskMemberAccess author, bool participate = true, bool seen = false)
        {
            var request = HelpdeskRequest.Create(author.UserId, author.PeriodId, HelpdeskRequestOrigin.Web,
                HelpdeskRequestType.Problem, title, "Privado", HelpdeskVisibility.Private, now).Value;
            var participant = HelpdeskParticipant.ForAuthor(request);
            repository.Add(request, participate ? participant : null);
            var first = request.RecordFact(HelpdeskFactKind.Reply, "comment:1", now);
            db.Add(first);
            if (seen) Assert.True(participant.MarkSeen(first.Revision));
            return request;
        }

        Assert.True((await unit.ExecuteInTransactionAsync(_ =>
        {
            var active = Add("Aguja activa", actor, seen: true);
            db.Add(active.RecordFact(HelpdeskFactKind.Resolution, "status:1", now));
            db.Add(active.RecordFact(HelpdeskFactKind.Reopening, "status:2", now));
            var read = Add("Aguja anterior", actor, seen: true);
            var removed = read.RecordFact(HelpdeskFactKind.Reply, "comment:2", now);
            Assert.True(removed.Withdraw(now.AddSeconds(1)));
            db.Add(removed);
            Add("Otro pendiente", actor);
            Add("Sin participante", actor, participate: false);
            Add("Otra cuenta", actor with { UserId = Guid.CreateVersion7() });
            Add("Otro período", actor with { PeriodId = Guid.CreateVersion7() });
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);

        var reader = services.GetRequiredService<IHelpdeskRequestReader>();
        var access = new HelpdeskReadAccess(tenantId, actor, null, true);
        var batch = await reader.ListAsync(All, access, true, null, Ct);
        Assert.Equal(3, batch.BoundedCount);
        Assert.Equal(2, batch.Unseen);
        Assert.False(Assert.Single(batch.Page.Items, row => row.Item.Title == "Aguja anterior").Item.Unseen);
        var query = All with { OnlyUnseen = true, Search = "aguja" };
        var found = await reader.ListAsync(query, access, true, null, Ct);
        Assert.Equal(2, found.Unseen);
        Assert.Equal(1, found.BoundedCount);
        var row = Assert.Single(found.Page.Items).Item;
        Assert.Equal("Aguja activa", row.Title);
        Assert.True(row.Unseen);
        var empty = await reader.ListAsync(query with { Status = "Resolved", CreatedToUtc = now }, access, true, null, Ct);
        Assert.Empty(empty.Page.Items);
        Assert.Equal(2, empty.Unseen);
        var firstPage = await reader.ListAsync(All with { OnlyUnseen = true, Limit = 1 }, access, true, null, Ct);
        Assert.True(firstPage.Page.HasMore);
        var secondPage = await reader.ListAsync(All with { OnlyUnseen = true, After = firstPage.Page.NextCursor }, access, true, null, Ct);
        Assert.NotEqual(Assert.Single(firstPage.Page.Items).Item.Id, Assert.Single(secondPage.Page.Items).Item.Id);
        Assert.Equal(2, secondPage.Unseen);
        await AssertPrivateAsync(reader, access, actor);

        Assert.True((await unit.ExecuteInTransactionAsync(_ =>
        {
            for (var index = 2; index < 1000; index++) Add("Pendiente", actor);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        Assert.Equal(1000, (await reader.ListAsync(query, access, true, null, Ct)).Unseen);
        Assert.True((await unit.ExecuteInTransactionAsync(_ =>
        {
            Add("Adicional", actor);
            Add("Excedente", actor);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        var capped = await reader.ListAsync(query, access, true, null, Ct);
        Assert.Equal(1001, capped.Unseen);
        Assert.Equal(1, capped.BoundedCount);
    }

    private static async Task AssertPrivateAsync(IHelpdeskRequestReader reader, HelpdeskReadAccess access, HelpdeskMemberAccess actor)
    {
        foreach (var changed in new[]
        {
            access with { TenantId = Guid.CreateVersion7() },
            access with { Member = actor with { TenantId = Guid.CreateVersion7() } },
            access with { Member = actor with { CanRequest = false } },
            access with { Member = actor with { UserId = Guid.CreateVersion7() } },
            access with { Member = actor with { PeriodId = Guid.CreateVersion7() } },
            access with { Member = null, CredentialId = Guid.CreateVersion7() },
        })
        {
            var denied = await reader.ListAsync(All, changed, true, null, Ct);
            Assert.Empty(denied.Page.Items);
            Assert.Equal(0, denied.Unseen);
            Assert.Equal(0, denied.BoundedCount);
        }

        foreach (var batch in new[]
        {
            await reader.ListAsync(All, access, false, null, Ct),
            await reader.ListAsync(All, access, true, "Privado", Ct),
        })
        {
            Assert.NotEmpty(batch.Page.Items);
            Assert.All(batch.Page.Items, row => Assert.False(row.Item.Unseen));
            Assert.Equal(0, batch.Unseen);
        }
    }
}
