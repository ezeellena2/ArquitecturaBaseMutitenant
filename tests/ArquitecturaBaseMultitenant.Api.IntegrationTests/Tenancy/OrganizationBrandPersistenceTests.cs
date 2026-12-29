using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Resources;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>Los dos registros de Marca están aislados por RLS y el historial conserva a la persona frente a un programa.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class OrganizationBrandPersistenceTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Tenant_policies_hide_both_tables_and_the_history_keeps_only_the_ten_latest_choices()
    {
        var (acme, author) = await OrganizationBrandFixture.CreateAsync(factory.Services, Ct);
        var (beta, _) = await OrganizationBrandFixture.CreateAsync(factory.Services, Ct);
        uint version = 0;
        for (var i = 1; i <= 12; i++)
            version = await OrganizationBrandFixture.SaveAsync(factory.Services, acme, version, $"#{i:X6}", Ct, author);

        Assert.Equal((1, 10), await CountAsync(acme));
        Assert.Equal((0, 0), await CountAsync(beta));
        await using (var other = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, beta, Ct))
        {
            await using var change = new NpgsqlCommand("""
                UPDATE tenant."OrganizationBrands" SET "Font" = 'poppins' WHERE "TenantId" = @acme
                """, other);
            change.Parameters.AddWithValue("acme", acme);
            Assert.Equal(0, await change.ExecuteNonQueryAsync(Ct));
            await using var erase = new NpgsqlCommand("""
                DELETE FROM tenant."OrganizationBrandRevisions" WHERE "TenantId" = @acme
                """, other);
            erase.Parameters.AddWithValue("acme", acme);
            Assert.Equal(0, await erase.ExecuteNonQueryAsync(Ct));
        }
        Assert.Equal((0, 0), await CountAsync(null));
        var history = await DetailAsync(acme);
        Assert.Equal(version, history.Version);
        Assert.Equal(author, history.SavedByUserId);
        Assert.Equal("Lucía Fernández", history.Revisions[0].SavedBy);
        Assert.Equal(Enumerable.Range(3, 10).Reverse(), history.Revisions.Select(row => row.Number));

        var program = Guid.NewGuid();
        version = await OrganizationBrandFixture.SaveAsync(factory.Services, acme, version, "#ABCDEF", Ct, integration: program);
        await OrganizationBrandFixture.SaveAsync(factory.Services, acme, version, null, Ct, integration: program);
        var updated = await DetailAsync(acme);
        Assert.Null(updated.SavedByUserId);
        Assert.Equal(AuditTexts.Actor(Domain.Auditing.AuditActorKind.Integration, null), updated.Revisions[0].SavedBy);
        Assert.Null(updated.Colors.Primary);
        Assert.Null(updated.Revisions[0].Colors.Primary);
        Assert.Equal(12, updated.Revisions[1].Number);
        Assert.Equal((1, 10), await CountAsync(acme));
    }

    [Fact]
    public async Task The_live_author_is_anonymized_after_account_deletion_without_losing_the_revision()
    {
        var (tenantId, author) = await OrganizationBrandFixture.CreateAsync(factory.Services, Ct);
        await OrganizationBrandFixture.SaveAsync(factory.Services, tenantId, 0, "#012345", Ct, author);
        var before = Assert.Single((await DetailAsync(tenantId)).Revisions);
        Assert.Equal("Lucía Fernández", before.SavedBy);
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
        var deleted = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var started = await users.RequestDeletionAsync(author, "Prueba", DateTime.UnixEpoch, 1, token);
            Assert.True(started.IsSuccess);
            return await users.CompleteDeletionAsync(author, DateTime.UnixEpoch.AddDays(2), token);
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(deleted.IsSuccess);
        var after = Assert.Single((await DetailAsync(tenantId)).Revisions);
        Assert.Equal(before.Colors, after.Colors);
        Assert.Equal(FormattingTexts.DeletedAccount, after.SavedBy);
    }

    private async Task<OrganizationBrandRow> DetailAsync(Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return Assert.IsType<OrganizationBrandRow>(
            await scope.ServiceProvider.GetRequiredService<IOrganizationBrandReader>().FindDetailAsync(Ct));
    }

    private async Task<(int, int)> CountAsync(Guid? tenantId)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);
        await using var command = new NpgsqlCommand("""
            SELECT (SELECT count(*)::int FROM tenant."OrganizationBrands"),
                   (SELECT count(*)::int FROM tenant."OrganizationBrandRevisions")
            """, connection);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        Assert.True(await reader.ReadAsync(Ct));
        return (reader.GetInt32(0), reader.GetInt32(1));
    }
}
