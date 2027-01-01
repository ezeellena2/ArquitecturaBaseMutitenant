using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>SP-15. Compara la baja en bloque con la regla de dominio para un pedido pendiente y otro entregado.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskAccountDeletionTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Deletion_requires_the_owning_transaction_and_preserves_the_organization_files_even_when_disabled()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(host, account, "Baja en Soporte", Ct);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var deletion = new AccountDeletionContext(account.UserId, nowUtc, tenantId, TenantKind.Business);
        var participant = Assert.Single(services.GetServices<IAccountDeletionParticipant>(),
            item => item.GetType().Name == "HelpdeskAccountDeletionParticipant");
        var db = services.GetRequiredService<ApplicationDbContext>();
        var work = services.GetRequiredService<IUnitOfWork>();
        var rows = await SeedAsync(services, deletion, work);
        db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<InvalidOperationException>(() => participant.ExecuteAsync(deletion, Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => participant.ExecuteAsync(deletion with { TenantId = Guid.NewGuid() }, Ct));

        async Task<Result> ExecuteAsync(bool commit) => await work.ExecuteInTransactionAsync(async token =>
        {
            await participant.ExecuteAsync(deletion, token);
            return commit ? Result.Success() : Result.Failure(HelpdeskRequestErrors.NotFound);
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True((await ExecuteAsync(false)).IsFailure);
        var requests = db.Set<HelpdeskRequest>().AsNoTracking().Where(row => row.TenantId == tenantId);
        var links = db.Set<HelpdeskParticipant>().AsNoTracking().Where(row => row.TenantId == tenantId);
        Assert.Equal(2, await requests.CountAsync(row => row.AuthorId == account.UserId, Ct));
        Assert.Equal(2, await links.CountAsync(row => row.UserId == account.UserId, Ct));
        var messages = db.Set<HelpdeskMessage>().AsNoTracking().Where(row => row.TenantId == tenantId);
        Assert.Equal(2, await messages.CountAsync(row => row.AuthorId == account.UserId, Ct));
        var grants = db.Set<HelpdeskVideoGrant>().AsNoTracking().Where(row => row.TenantId == tenantId);
        Assert.Equal(2, await grants.CountAsync(row => row.UserId == account.UserId && row.PeriodId != Guid.Empty, Ct));
        await CheckMembershipEndAsync(services, deletion, rows, links, requests);
        Assert.Single(await grants.Where(row => row.UserId == account.UserId && row.PeriodId == Guid.Empty).ToListAsync(Ct));
        Assert.True(await grants.AnyAsync(row => row.PeriodId == rows[1].AuthorPeriodId && row.UserId == account.UserId, Ct));
        Assert.True((await ExecuteAsync(true)).IsSuccess);
        Assert.True((await ExecuteAsync(true)).IsSuccess);
        Assert.Equal(2, await grants.CountAsync(row => row.UserId == Guid.Empty && row.PeriodId == Guid.Empty, Ct));
        Assert.True(await grants.AnyAsync(row => row.UserId == rows[2].AuthorId && row.PeriodId == rows[2].AuthorPeriodId, Ct));
        Assert.Equal(2, await messages.CountAsync(row => row.AuthorId == null && row.AuthorPeriodId == null
            && row.DeliveryState == HelpdeskDeliveryState.Stopped && row.Text == "Prueba", Ct));
        Assert.Equal(rows[2].AuthorId, (await messages.SingleAsync(row => row.AuthorId != null, Ct)).AuthorId);
        var actual = await requests.ToDictionaryAsync(row => row.Id, Ct);
        Assert.Equal(rows.Length, actual.Count);
        foreach (var expected in rows)
        {
            if (expected.AuthorId == account.UserId) expected.RemoveAuthor();
            var saved = actual[expected.Id];
            Assert.Equal((expected.AuthorId, expected.AuthorPeriodId, expected.Revision, expected.DeliveryState, expected.NextAttemptAtUtc),
                (saved.AuthorId, saved.AuthorPeriodId, saved.Revision, saved.DeliveryState, saved.NextAttemptAtUtc));
            Assert.Equal((expected.Title, expected.Description, expected.LastChangedAtUtc, expected.JiraId),
                (saved.Title, saved.Description, saved.LastChangedAtUtc, saved.JiraId));
        }
        Assert.Equal(rows[2].AuthorId, (await links.SingleAsync(Ct)).UserId);
        Assert.Equal(rows[0].Id, (await db.Set<HelpdeskRequestFile>().AsNoTracking().SingleAsync(file => file.TenantId == tenantId, Ct)).RequestId);
    }

    private static async Task CheckMembershipEndAsync(IServiceProvider services, AccountDeletionContext deletion,
        HelpdeskRequest[] rows, IQueryable<HelpdeskParticipant> links, IQueryable<HelpdeskRequest> requests)
    {
        var participant = Assert.Single(services.GetServices<IMembershipEndParticipant>(),
            item => item.GetType().Name == "HelpdeskMembershipEndParticipant");
        var ended = new MembershipEndContext(deletion.TenantId!.Value, Guid.NewGuid(), rows[0].AuthorPeriodId, deletion.UserId, null);
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            await participant.OnEndedAsync(ended, token);
            await participant.OnEndedAsync(ended, token);
            await participant.OnEndedAsync(ended with { PeriodId = null }, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
        Assert.Equal(rows[1].Id, (await links.SingleAsync(row => row.UserId == deletion.UserId, Ct)).RequestId);
        Assert.Equal(rows[0].AuthorPeriodId, (await requests.SingleAsync(row => row.Id == rows[0].Id, Ct)).AuthorPeriodId);
    }

    private static async Task<HelpdeskRequest[]> SeedAsync(IServiceProvider services, AccountDeletionContext deletion, IUnitOfWork work)
    {
        var requests = services.GetRequiredService<IHelpdeskRequestRepository>();
        HelpdeskRequest Create(Guid userId) => HelpdeskRequest.Create(userId, Guid.NewGuid(), HelpdeskRequestOrigin.Web,
            HelpdeskRequestType.Problem, "Prueba", "Detalle", HelpdeskVisibility.Private, deletion.NowUtc.AddDays(-1)).Value;
        HelpdeskRequest[] rows = [Create(deletion.UserId), Create(deletion.UserId), Create(Guid.NewGuid())];
        Assert.True(rows[1].LinkTicket("10555", "SOP-5", deletion.NowUtc));
        var result = await work.ExecuteInTransactionAsync(_ =>
        {
            foreach (var row in rows)
            {
                requests.Add(row, HelpdeskParticipant.ForAuthor(row));
                services.GetRequiredService<ApplicationDbContext>().Add(HelpdeskVideoGrant.Create(Guid.NewGuid(),
                    row.AuthorId!.Value, row.AuthorPeriodId!.Value, 1024, deletion.NowUtc, deletion.NowUtc.AddHours(1), null));
                services.GetRequiredService<ApplicationDbContext>().Add(HelpdeskMessage.Reply(row, row.AuthorId!.Value,
                    row.AuthorPeriodId!.Value, "Prueba", deletion.NowUtc).Value);
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
        await ContractExamplePhoto.StoreAsync(services, HelpdeskCapture.Use, "archivo.png",
            fileId => requests.AddCapture(HelpdeskRequestFile.Create(rows[0].Id, fileId, 0)), Ct);
        return rows;
    }
}
