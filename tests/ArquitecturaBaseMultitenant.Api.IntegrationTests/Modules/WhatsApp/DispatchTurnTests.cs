using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class DispatchCutoverTests
{
    [Fact]
    public async Task A_concurrent_turn_survives_the_first_producers_rollback_without_a_rescue()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var app = new ApiFactory { ManualDispatch = true };
        await app.InitializeAsync();
        await using var admin = NpgsqlDataSource.Create(app.AdminConnectionString);
        await InstallOriginAsync(admin, ct);
        await using var activate = admin.CreateCommand("""
            UPDATE dispatch.routes SET origin='local', rabbit=true, generation=2 WHERE family='whatsapp'
            """);
        Assert.Equal(1, await activate.ExecuteNonQueryAsync(ct));

        var tenant = Guid.NewGuid();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var rollback = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = SendAsync(tenant, TimeSpan.Zero, abort: true);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(15), ct);
        var second = SendAsync(tenant, TimeSpan.Zero);
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(10));
            await using var blocked = admin.CreateCommand("""
                SELECT EXISTS(SELECT FROM pg_locks l JOIN pg_stat_activity a ON a.pid=l.pid
                    WHERE a.datname = current_database() AND l.locktype='transactionid' AND NOT l.granted)
                """);
            while (!second.IsCompleted && await blocked.ExecuteScalarAsync(limit.Token) is not true)
                await Task.Delay(50, limit.Token);
        }
        finally
        {
            rollback.SetResult();
        }
        Assert.NotNull(await first);
        var winner = Assert.IsType<DownloadChatMedia>(await second);
        Assert.Null(await SendAsync(tenant, TimeSpan.Zero));
        await using var count = admin.CreateCommand("SELECT count(*) FROM dispatch.dispatch_events WHERE queue='whatsapp'");
        Assert.Equal(1L, await count.ExecuteScalarAsync(ct));
        var other = Guid.NewGuid();
        var later = Assert.IsType<DownloadChatMedia>(await SendAsync(other, TimeSpan.FromHours(1)));
        Assert.NotNull(await SendAsync(other, TimeSpan.Zero));
        await ReleaseTurnAsync(other, later);
        Assert.Null(await SendAsync(other, TimeSpan.Zero));
        await using var reverse = admin.CreateCommand("UPDATE dispatch.routes SET rabbit=false,generation=3 WHERE family='whatsapp'");
        Assert.Equal(1, await reverse.ExecuteNonQueryAsync(ct));
        Assert.Null(await SendAsync(tenant, TimeSpan.Zero));
        await ReleaseTurnAsync(tenant, winner);
        // Una ruta pausada debe revertir también la reserva, de modo que se pueda volver a intentar.
        await Assert.ThrowsAsync<InvalidOperationException>(() => SendAsync(tenant, TimeSpan.Zero));
        Assert.Equal(3L, await count.ExecuteScalarAsync(ct));
        await using var resume = admin.CreateCommand("UPDATE dispatch.routes SET rabbit=true,generation=4 WHERE family='whatsapp'");
        Assert.Equal(1, await resume.ExecuteNonQueryAsync(ct));
        Assert.NotNull(await SendAsync(tenant, TimeSpan.Zero));
        Assert.Equal(4L, await count.ExecuteScalarAsync(ct));

        async Task ReleaseTurnAsync(Guid id, DownloadChatMedia message)
        {
            await using var scope = app.Services.CreateAsyncScope();
            using var access = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(id);
            await scope.ServiceProvider.GetRequiredService<IOrganizationTurnQueue>().ReleaseAsync(message, ct);
        }

        async Task<DownloadChatMedia?> SendAsync(Guid id, TimeSpan delay, bool abort = false)
        {
            await using var scope = app.Services.CreateAsyncScope();
            using var access = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(id);
            DownloadChatMedia? sent = null;
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                sent = await scope.ServiceProvider.GetRequiredService<IOrganizationTurnQueue>()
                    .TrySendAsync(key => new DownloadChatMedia(id, key), delay, token);
                if (!abort) return Result.Success();
                started.SetResult();
                await rollback.Task.WaitAsync(token);
                return Result.Failure(Error.Conflict("Test.Rollback", "Rollback."));
            }, CommitPolicy.OnSuccess, ct);
            return sent;
        }
    }
}
