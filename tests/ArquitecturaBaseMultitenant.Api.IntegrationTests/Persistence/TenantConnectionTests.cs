using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>
/// Comprueba que una conexión reutilizada reciba el espacio de cada alcance y lo limpie al quedar sin
/// contexto. Evita heredar el aislamiento de una petición anterior.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class TenantConnectionTests(ApiFactory factory)
{
    [Fact]
    public async Task Pooled_connection_receives_each_scopes_tenant_and_clears_it_for_an_unscoped_request()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = new NpgsqlConnectionStringBuilder(factory.RuntimeConnectionString)
        {
            Pooling = true,
            MaxPoolSize = 1,
            ApplicationName = $"tenant-connection-{Guid.NewGuid():N}",
        }.ConnectionString;
        await using var services = PersistenceServices(connectionString);

        var firstTenant = Guid.NewGuid();
        var secondTenant = Guid.NewGuid();
        var first = await ReadSessionAsync(services, firstTenant, cancellationToken);
        var second = await ReadSessionAsync(services, secondTenant, cancellationToken);
        var unscoped = await ReadSessionAsync(services, null, cancellationToken);

        Assert.Equal(first.BackendPid, second.BackendPid);
        Assert.Equal(second.BackendPid, unscoped.BackendPid);
        Assert.Equal(firstTenant, first.SessionTenant);
        Assert.Equal(secondTenant, second.SessionTenant);
        Assert.Null(unscoped.SessionTenant);
    }

    [Fact]
    public async Task Enter_and_access_binding_reject_an_already_open_connection_before_mutating_scope()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var services = PersistenceServices(factory.RuntimeConnectionString);

        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>();
        var initializer = scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>();

        await context.Database.OpenConnectionAsync(cancellationToken);

        var targetTenant = Guid.NewGuid();
        Assert.Throws<InvalidOperationException>(() => tenantScope.Enter(targetTenant));
        Assert.Throws<InvalidOperationException>(() => tenantScope.Enter(targetTenant, TenantKind.Business));
        Assert.Throws<InvalidOperationException>(() => initializer.SetFromAccess(targetTenant, TenantKind.Business));
        Assert.Null(tenantContext.TenantId);
        Assert.Null(tenantContext.TenantKind);

        await context.Database.CloseConnectionAsync();

        using (tenantScope.Enter(targetTenant))
        {
            await context.Database.OpenConnectionAsync(cancellationToken);
            Assert.Equal(targetTenant.ToString("D"), await SessionTenantAsync(context, cancellationToken));
        }
    }

    [Fact]
    public async Task Execution_actor_entry_rejects_an_already_open_connection_before_binding_its_tenant()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var services = PersistenceServices(factory.RuntimeConnectionString);

        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var tenantContext = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        var actors = scope.ServiceProvider.GetRequiredService<IExecutionActorScope>();
        var targetTenant = Guid.NewGuid();
        var actor = new ExecutionActor(Guid.NewGuid(), Access.Business, targetTenant, "es-AR", "America/Argentina/Buenos_Aires")
        {
            TenantKind = TenantKind.Business,
        };

        // La conexión abierta ya tiene su app.tenant_id: el actor no lo cambiaría hasta la próxima apertura.
        await context.Database.OpenConnectionAsync(cancellationToken);
        Assert.Throws<InvalidOperationException>(() => actors.Enter(actor));
        Assert.Null(tenantContext.TenantId);
        Assert.Null(tenantContext.TenantKind);
        Assert.Equal(string.Empty, await SessionTenantAsync(context, cancellationToken));
        await context.Database.CloseConnectionAsync();

        using (actors.Enter(actor))
        {
            await context.Database.OpenConnectionAsync(cancellationToken);
            Assert.Equal(targetTenant.ToString("D"), await SessionTenantAsync(context, cancellationToken));
            await context.Database.CloseConnectionAsync();
        }
    }

    private static ServiceProvider PersistenceServices(string connectionString)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:appdb"] = connectionString,
            })
            .Build();
        return new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddLogging()
            .AddPersistence(configuration)
            .BuildServiceProvider();
    }

    private static async Task<string?> SessionTenantAsync(ApplicationDbContext context, CancellationToken cancellationToken)
    {
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT current_setting('app.tenant_id', true)";
        return (string?)await command.ExecuteScalarAsync(cancellationToken);
    }

    private static async Task<(int BackendPid, Guid? SessionTenant)> ReadSessionAsync(
        IServiceProvider services,
        Guid? tenantId,
        CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        using var tenantScope = tenantId is { } id
            ? scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(id)
            : null;
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await context.Database.OpenConnectionAsync(cancellationToken);
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT pg_backend_pid(), current_setting('app.tenant_id', true)";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        Assert.True(await reader.ReadAsync(cancellationToken));
        var value = reader.IsDBNull(1) ? null : reader.GetString(1);
        return (reader.GetInt32(0), string.IsNullOrWhiteSpace(value) ? null : Guid.Parse(value));
    }
}
