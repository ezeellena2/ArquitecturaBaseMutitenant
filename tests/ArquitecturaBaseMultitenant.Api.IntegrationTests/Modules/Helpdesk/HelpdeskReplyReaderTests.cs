using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>B15. La consulta de respuestas vigentes es acotada y no avanza el corte personal de lectura.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskReplyReaderTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Latest_filters_before_limiting_and_never_marks_the_conversation_seen()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Respuestas");
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var request = await SeedAsync(services, owner.UserId, HelpdeskVisibility.Private);
        var db = services.GetRequiredService<ApplicationDbContext>();
        await CheckReaderAsync(services, db, request);
    }

    internal static async Task<HelpdeskRequest> SeedAsync(IServiceProvider services, Guid userId, HelpdeskVisibility visibility)
    {
        var member = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(userId, Ct);
        var period = member!.PeriodId!.Value;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(-10);
        var request = HelpdeskRequest.Create(userId, period, HelpdeskRequestOrigin.Web,
            HelpdeskRequestType.Problem, "Prueba", "Detalle", visibility, now).Value;
        var participant = HelpdeskParticipant.ForAuthor(request);
        var unit = services.GetRequiredService<IUnitOfWork>();
        Assert.True((await unit.ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IHelpdeskRequestRepository>().Add(request, participant);
            Seed(db, request, now);
            Assert.True(participant.MarkSeen(1));
            db.Add(HelpdeskMessage.Reply(request, userId, period, "Respuesta local", now.AddSeconds(30)).Value);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);

        return request;
    }

    private static async Task CheckReaderAsync(IServiceProvider services, ApplicationDbContext db, HelpdeskRequest request)
    {
        var reader = services.GetRequiredService<IHelpdeskReplyReader>();
        var page = await reader.LatestAsync(request.Id, 10, Ct);
        Assert.Equal(["Editada", "5", "4", "3", "2"], page.Select(row => row.Item.Text));
        Assert.NotNull(page[0].Item.EditedAtUtc);
        Assert.Equal("Editada", Assert.Single(await reader.LatestAsync(request.Id, 1, Ct)).Item.Text);
        Assert.Empty(await reader.LatestAsync(Guid.CreateVersion7(), 5, Ct));
        Assert.Equal(1, await db.Set<HelpdeskParticipant>().AsNoTracking().Where(p => p.RequestId == request.Id)
            .Select(p => p.SeenRevision).SingleAsync(Ct));
    }

    private static void Seed(ApplicationDbContext db, HelpdeskRequest request, DateTime now)
    {
        foreach (var second in new[] { 1, 2, 4, 5, 6, 7, 8, 3 })
        {
            var at = now.AddSeconds(second);
            var fact = request.RecordFact(HelpdeskFactKind.Reply, $"comment:{second}", at);
            var text = second.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var reply = HelpdeskMessage.Publish(fact, text, text, at);
            if (second == 6) Assert.True(reply.SyncText("Editada", now.AddSeconds(9)));
            if (second == 7) Assert.True(fact.Withdraw(now.AddSeconds(10)));
            if (second == 8) Assert.True(reply.SyncText(null, now.AddSeconds(11)));
            db.Add(fact);
            db.Add(reply);
        }
    }
}
