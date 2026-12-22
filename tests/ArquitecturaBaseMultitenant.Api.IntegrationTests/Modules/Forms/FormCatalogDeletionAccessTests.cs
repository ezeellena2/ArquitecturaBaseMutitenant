using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormCatalogDeletionAccessTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("permission", HttpStatusCode.Forbidden)]
    [InlineData("membership", HttpStatusCode.Forbidden)]
    [InlineData("account", HttpStatusCode.Forbidden)]
    [InlineData("organization", HttpStatusCode.Forbidden)]
    [InlineData("module", HttpStatusCode.NotFound)]
    public async Task Revocation_after_reading_the_catalog_withholds_the_preview(string change, HttpStatusCode expected)
    {
        var read = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddScoped<FormCatalogDeletionReader>();
            services.Replace(ServiceDescriptor.Scoped<IFormCatalogDeletionReader>(provider =>
                new PausedReader(provider.GetRequiredService<FormCatalogDeletionReader>(), read, resume.Task)));
        }));
        var (client, tenant, ownerId) = await FormsTestData.BusinessAsync(factory, "Revisión de borrado");
        using var owner = client;
        using var manager = await FormsTestData.MemberAsync(factory, host, tenant, Permissions.Forms.CatalogsManage);
        var catalog = await FormsTestData.CreateManualAsync(factory, tenant, "Sedes", ("A", "Norte"));
        var request = manager.GetAsync($"{FormsTestData.Catalogs}/{catalog.Id}/deletion", Ct);
        try
        {
            await read.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
            if (change == "module")
                await FormPublicationExecutionTests.SetFormsEnabledAsync(factory.Services, tenant, false);
            else
                await RevokeAsync(tenant, ownerId, change);
        }
        finally
        {
            resume.TrySetResult();
        }

        using var response = await request;
        Assert.Equal(expected, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.True(problem.TryGetProperty("code", out _));
        foreach (var field in new[] { "canDelete", "version", "ownOptionCount", "reason" })
            Assert.False(problem.TryGetProperty(field, out _));
    }

    private async Task RevokeAsync(Guid tenantId, Guid ownerId, string change)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            if (change == "organization")
            {
                var organization = await services.GetRequiredService<ITenantRepository>().GetByIdAsync(tenantId, ct);
                Assert.NotNull(organization);
                return organization.Suspend();
            }
            if (change is "membership" or "account")
            {
                var member = await db.Members.SingleAsync(row => row.UserId != ownerId, ct);
                return change == "membership" ? member.Deactivate()
                    : await services.GetRequiredService<IUserRepository>().SuspendAsync(member.UserId!.Value, ct);
            }

            var role = await db.Roles.SingleAsync(row => !row.IsSystemRole, ct);
            return role.Update(role.Name, role.Description, role.Scope, null, [Permissions.Forms.CatalogsRead]);
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    private sealed class PausedReader(FormCatalogDeletionReader inner, TaskCompletionSource read, Task resume)
        : IFormCatalogDeletionReader
    {
        public async Task<FormCatalogDeletionRow?> FindAsync(Guid catalogId, CancellationToken ct)
        {
            var row = await inner.FindAsync(catalogId, ct);
            Assert.NotNull(row);
            read.TrySetResult();
            await resume.WaitAsync(TimeSpan.FromSeconds(30), ct);
            return row;
        }
    }
}
