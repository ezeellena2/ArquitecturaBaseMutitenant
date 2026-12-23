using System.Security.Claims;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormCatalogDeletionConfirmationTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Confirmation_rechecks_use_and_access_after_waiting_even_when_the_version_did_not_change(bool disableForms)
    {
        var (browser, tenant, actor) = await FormsTestData.BusinessAsync(factory, "Confirmación");
        using var owner = browser;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Confirmar", ("A", "Uno"));
        Task<Result> CheckAsync(uint version) => CheckAsAsync(tenant, actor, catalog.Id, version);

        var missing = await CheckAsync(0);
        Assert.Equal("Request.Invalid", missing.Error.Code);
        var stale = await CheckAsync(catalog.Version + 1);
        Assert.Equal("General.ConcurrencyConflict", stale.Error.Code);
        AssertBlocked(await CheckAsync(catalog.Version), "HistoryIncomplete");
        var (another, other, peer) = await FormsTestData.BusinessAsync(factory, "Otra organización");
        using var neighbor = another;
        var foreign = await CheckAsAsync(other, peer, catalog.Id, catalog.Version);
        Assert.Equal(FormCatalogErrors.NotFoundCode, foreign.Error.Code);
        var forbidden = await CheckAsAsync(tenant, peer, catalog.Id, catalog.Version);
        Assert.Equal("Http.Forbidden", forbidden.Error.Code);

        await using var connection = new NpgsqlConnection(factory.RuntimeConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using var writer = new NpgsqlCommand("""
            SELECT set_config('app.tenant_id', @tenant::text, true);
            INSERT INTO tenant."FormAuthoringOutcomes" ("TenantId", "ProposalId", "CreatedId", "Kind", "TurnId", "Provenance")
            VALUES (@tenant, gen_random_uuid(), @catalog, 'CatalogImport', gen_random_uuid(), '{}');
            """, connection, transaction);
        writer.Parameters.AddWithValue("tenant", tenant);
        writer.Parameters.AddWithValue("catalog", catalog.Id);
        await writer.ExecuteNonQueryAsync(Ct);
        var pending = CheckAsync(catalog.Version);
        try
        {
            await FormsTestData.WaitForRowWaiterAsync(factory, "tenant.\"FormCatalogs\"");
            if (disableForms) await FormPublicationExecutionTests.SetFormsEnabledAsync(factory.Services, tenant, false);
        }
        finally { await transaction.CommitAsync(Ct); }
        var result = await pending;
        if (disableForms) Assert.Equal(FormCatalogErrors.NotFoundCode, result.Error.Code);
        else AssertBlocked(result, "Used");

        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var access = services.GetRequiredService<ITenantScope>().Enter(tenant);
        var db = services.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(catalog.Version, await db.Set<FormCatalog>().Where(c => c.Id == catalog.Id).Select(c => c.Version).SingleAsync(Ct));
        Assert.False(await db.Set<AuditEntry>().AnyAsync(entry => entry.EntityType == nameof(FormCatalog)
            && entry.EntityId == catalog.Id && entry.Action == AuditAction.Deleted, Ct));
    }

    private static void AssertBlocked(Result result, string reason)
    {
        Assert.Equal(ErrorType.Conflict, result.Error.Type);
        Assert.Equal("Forms.Catalog.DeletionBlocked", result.Error.Code);
        var field = Assert.Single(result.Error.Metadata!);
        Assert.Equal("reason", field.Key);
        Assert.Equal(reason, field.Value);
    }

    private async Task<Result> CheckAsAsync(Guid tenant, Guid actor, Guid id, uint version)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var accessor = services.GetRequiredService<IHttpContextAccessor>();
        var previous = accessor.HttpContext;
        accessor.HttpContext = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity([
                new Claim("sub", actor.ToString("D")),
                new Claim("access", "business"),
                new Claim("tenant_id", tenant.ToString("D")),
            ], "Integration")),
        };
        try
        {
            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
            return await services.GetRequiredService<IFormCatalogDeletionService>().CheckConfirmationAsync(id, version, Ct);
        }
        finally { accessor.HttpContext = previous; }
    }
}
