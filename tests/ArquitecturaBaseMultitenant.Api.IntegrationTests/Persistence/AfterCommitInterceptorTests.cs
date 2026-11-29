using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Isolation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>
/// Lo que se deja para después del commit (guardado.md, <c>IAfterCommit</c>) corre con la transacción ya confirmada: si una
/// acción falla, lo guardado queda, las demás siguen y la falla queda en el log, con la base real.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AfterCommitInterceptorTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_action_that_fails_after_the_commit_undoes_nothing_stops_nothing_and_is_logged()
    {
        var tenant = new TenantContext();
        tenant.SetFromAccess(Guid.NewGuid(), TenantKind.Personal);
        var logger = new FakeLogger<AfterCommitInterceptor>();
        var afterCommit = new AfterCommitInterceptor(logger);
        await using var context = new IsolationApplicationDbContext(new DbContextOptionsBuilder<IsolationApplicationDbContext>()
            .UseNpgsql(factory.RuntimeConnectionString)
            .ReplaceService<IModelCustomizer, IsolationModelCustomizer>()
            .AddInterceptors(new AuditableEntityInterceptor(new SystemCurrentUser(), TimeProvider.System), afterCommit)
            .Options, tenant);
        var unitOfWork = new UnitOfWork(context, tenant, new RecentPlatformProofContext(), TimeProvider.System,
            new FakeLogger<UnitOfWork>());
        var widget = new Widget(tenant.RequiredTenantId, "after commit");
        var ran = new List<string>();

        var result = await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            context.Set<Widget>().Add(widget);
            afterCommit.Add(() => ran.Add("log"));
            afterCommit.Add(_ => Task.FromException(new InvalidOperationException("secret detail of the failed reread")));
            afterCommit.Add(async _ =>
            {
                await Task.Yield();
                ran.Add("reread");
            });
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(["log", "reread"], ran.ToArray());
        Assert.Equal(1, await CountAsync(tenant.RequiredTenantId, widget.Id));
        var records = logger.Collector.GetSnapshot();
        Assert.Contains(records, record => record.Level == LogLevel.Warning
            && record.Message.Contains("after-commit action failed", StringComparison.Ordinal));
        Assert.Contains(records, record => record.Level == LogLevel.Error
            && record.Message.Contains("Failed AfterCommitInterceptor: InvalidOperationException", StringComparison.Ordinal));
        Assert.DoesNotContain(records, record => record.Message.Contains("secret detail", StringComparison.Ordinal));
    }

    private async Task<long> CountAsync(Guid tenantId, Guid id)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);
        await using var command = new NpgsqlCommand("SELECT count(*) FROM tenant.\"Widgets\" WHERE \"Id\" = @id", connection);
        command.Parameters.AddWithValue("id", id);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }
}
