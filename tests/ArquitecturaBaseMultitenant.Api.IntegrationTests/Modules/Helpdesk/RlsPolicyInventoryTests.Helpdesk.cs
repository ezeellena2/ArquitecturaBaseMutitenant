using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>El barrido descubre organizaciones con reservas vencidas sin abrir la lectura de sus videos.</summary>
public sealed partial class RlsPolicyInventoryTests
{
    [Fact]
    public async Task Helpdesk_video_discovery_returns_only_expired_organizations_without_exposing_grants()
    {
        var ct = TestContext.Current.CancellationToken;
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, ct);
        var now = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var expired = await StageAsync("Reserva vencida", now.AddHours(-1));
        var active = await StageAsync("Reserva vigente", now.Add(HelpdeskVideoGrant.Lifetime));

        await using var worker = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, null, ct);
        await using var other = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, active, ct);
        await using var own = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, expired, ct);
        Assert.Empty(await VisibleAsync(worker));
        Assert.Equal([active], await VisibleAsync(other));
        Assert.Equal([expired], await VisibleAsync(own));

        // El corte futuro incluye ambas reservas. Solo el predicado de mt_owner excluye la vigente.
        await using var command = new NpgsqlCommand("""
            SELECT * FROM tenant.helpdesk_video_expired_organizations(CURRENT_TIMESTAMP + interval '1 day', @after, 100)
            WHERE "TenantId" IN (@expired, @active)
            """, worker);
        command.Parameters.AddWithValue("after", Guid.Empty);
        command.Parameters.AddWithValue("expired", expired);
        command.Parameters.AddWithValue("active", active);
        await using var reader = await command.ExecuteReaderAsync(ct);
        Assert.Equal(1, reader.FieldCount);
        Assert.Equal("TenantId", reader.GetName(0));
        Assert.True(await reader.ReadAsync(ct));
        Assert.Equal(expired, reader.GetGuid(0));
        Assert.False(await reader.ReadAsync(ct));

        async Task<Guid> StageAsync(string name, DateTime expiresAtUtc)
        {
            var tenant = await OrganizationJourney.StageAsync(host, owner, name, ct);
            await using var scope = HelpdeskPermissionChange.Open(host.Services, tenant);
            var services = scope.ServiceProvider;
            var member = await services.GetRequiredService<IMemberReader>().FindByUserIdAsync(owner.UserId, ct);
            var grant = HelpdeskVideoGrant.Create(Guid.CreateVersion7(), owner.UserId, member!.PeriodId!.Value,
                1, expiresAtUtc - HelpdeskVideoGrant.Lifetime, expiresAtUtc, null);
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ApplicationDbContext>().Add(grant);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, ct);
            Assert.True(saved.IsSuccess);
            return tenant;
        }

        async Task<Guid[]> VisibleAsync(NpgsqlConnection connection)
        {
            await using var query = new NpgsqlCommand("""
                SELECT ARRAY(SELECT "TenantId" FROM tenant."HelpdeskVideoGrants" WHERE "TenantId" IN (@expired, @active))
                """, connection);
            query.Parameters.AddWithValue("expired", expired);
            query.Parameters.AddWithValue("active", active);
            return Assert.IsType<Guid[]>(await query.ExecuteScalarAsync(ct));
        }
    }
}
