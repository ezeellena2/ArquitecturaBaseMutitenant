using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Tracing;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>La señal de recuperación usa la misma transacción del negocio y una cola real del catálogo.</summary>
public sealed class MessageQueueOutboxTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Outside_unit_of_work_send_throws_and_persists_nothing()
    {
        await using var host = factory.WithWebHostBuilder(_ => { });
        await using var scope = host.Services.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<IMessageQueue>();
        var before = await CountAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => queue.SendAsync(new NotifyAccountRecovery(), Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            queue.SendAsync(new NotifyAccountRecovery(), TimeSpan.FromSeconds(5), Ct));
        Assert.Equal(before, await CountAsync());
    }

    [Fact]
    public async Task Rollback_discards_row_and_subsequent_commit_in_same_scope_delivers_only_second_message()
    {
        var tracker = new TraceProbeTracker();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(tracker);
            services.RemoveAll<IQueuedMessageConsumer<NotifyAccountRecovery>>();
            services.AddScoped<IQueuedMessageConsumer<NotifyAccountRecovery>, TraceProbeConsumer>();
        }));
        await using var scope = host.Services.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<IMessageQueue>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var before = await CountAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => uow.ExecuteInTransactionAsync<Result>(async ct =>
        {
            await queue.SendAsync(new NotifyAccountRecovery(), ct);
            throw new OperationCanceledException(ct);
        }, CommitPolicy.OnSuccess, Ct));
        Assert.Equal(before, await CountAsync());
        Assert.False(tracker.HasDelivery);

        var result = await uow.ExecuteInTransactionAsync(async ct =>
        {
            await queue.SendAsync(new NotifyAccountRecovery(), TimeSpan.FromSeconds(1), ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
        await tracker.NextAsync(Ct);
        Assert.Equal(before + 1, await CountAsync());
        Assert.False(tracker.HasDelivery);
    }

    [Fact]
    public async Task Platform_signal_uses_null_scope_even_inside_an_organization()
    {
        await using var host = factory.WithWebHostBuilder(_ => { });
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var tenant = Guid.NewGuid();
        using var entered = services.GetRequiredService<ITenantScope>().Enter(tenant);
        var uow = services.GetRequiredService<IUnitOfWork>();
        var queue = services.GetRequiredService<IMessageQueue>();
        var before = await CountAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => uow.ExecuteInTransactionAsync(async ct =>
        {
            await queue.SendAsync(new NotifyAccountRecovery(tenant), ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct));
        Assert.Equal(before, await CountAsync());
        var result = await uow.ExecuteInTransactionAsync(async ct =>
        {
            await queue.SendAsync(new NotifyAccountRecovery(), ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
        Assert.Equal(before + 1, await CountAsync());
    }

    private async Task<long> CountAsync()
    {
        await using var db = new NpgsqlConnection(factory.AdminConnectionString);
        await db.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT count(*) FROM dispatch.dispatch_events
            WHERE contract='identity.notify-account-recovery' AND tenant_id IS NULL
            """, db);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }
}
