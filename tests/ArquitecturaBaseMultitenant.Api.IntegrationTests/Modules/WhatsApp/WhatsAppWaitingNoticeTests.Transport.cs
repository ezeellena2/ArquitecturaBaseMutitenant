using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>RabbitMQ y PostgreSQL locales, sin cron. Los correos se quedan en el outbox.</summary>
public sealed partial class WhatsAppWaitingNoticeTests
{
    [Fact]
    public async Task Two_real_consumers_recover_a_lost_notice_without_resending_an_uncertain_email()
    {
        await using var isolated = new ApiFactory { BackgroundJobs = false };
        await isolated.InitializeAsync();
        await using var world = new WaitingNoticeWorld(isolated);
        var desk = await world.OrganizationAsync(Ct);
        var team = await desk.TeamAsync(10, Ct);
        await desk.WaitAsync(team, 15, Ct);
        world.LoseQueue();

        await using var first = WhatsAppAttentionJourney.Host(isolated, new FakeGraph(), settings: Worker()).WithFakeCloud();
        await using var other = WhatsAppAttentionJourney.Host(isolated, new FakeGraph(), settings: Worker()).WithFakeCloud();
        await Task.WhenAll(FlowRetirementWorld.RunAsync(first), FlowRetirementWorld.RunAsync(other));
        var previous = await MailIdsAsync();
        Assert.False(await desk.IsMarkedAsync(team, Ct));
        await Task.WhenAll(FlowRetirementWorld.RecoverAsync(first), FlowRetirementWorld.RecoverAsync(other));
        await UntilAsync(() => desk.IsMarkedAsync(team, Ct));
        var id = Assert.Single((await MailIdsAsync()).Except(previous));

        // Se perdió la respuesta del proveedor. La señal de reactivación no reemplaza ese envío.
        await using var scope = world.Host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var message = await services.GetRequiredService<ApplicationDbContext>().OutboxMessages.SingleAsync(row => row.Id == id, ct);
            var lease = Guid.NewGuid();
            var nowUtc = world.Now.UtcDateTime;
            message.TryClaim(lease, nowUtc, TimeSpan.FromMinutes(1), 1);
            Assert.True(message.TryComplete(lease, OutboxAttemptOutcome.Uncertain, null, null, nowUtc, TimeSpan.FromMinutes(1), 1));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);

        await ChangeOrganizationAsync(first, desk.TenantId, tenant => tenant.Suspend());
        await ChangeOrganizationAsync(other, desk.TenantId, tenant => tenant.Activate());
        await using var admin = NpgsqlDataSource.Create(isolated.AdminConnectionString);
        await UntilAsync(async () =>
        {
            await using var query = admin.CreateCommand("""
                SELECT count(*) FROM dispatch.dispatch_events e JOIN dispatch.dispatch_effects f USING (origin, effect_key, revision)
                WHERE e.contract = 'whatsapp.check-waiting-notices' AND e.tenant_id = $1 AND f.status = 'done'
                """);
            query.Parameters.AddWithValue(desk.TenantId);
            return (long)(await query.ExecuteScalarAsync(Ct))! >= 3;
        });
        Assert.Equal(id, Assert.Single((await MailIdsAsync()).Except(previous)));
        Assert.Equal(OutboxStatus.Uncertain, await desk.ReadAsync(db =>
            db.OutboxMessages.Where(row => row.Id == id).Select(row => row.Status).SingleAsync(Ct)));

        Task<Guid[]> MailIdsAsync() => desk.ReadAsync(db => db.OutboxMessages
            .Where(row => row.UserId == desk.Account.UserId && row.Channel == "email").Select(row => row.Id).ToArrayAsync(Ct));
        static Dictionary<string, string> Worker() => new() { ["WhatsApp:ProcessInboundInBackground"] = "true" };
    }

    private static async Task UntilAsync(Func<Task<bool>> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        while (!await condition()) await Task.Delay(50, timeout.Token);
    }
}
