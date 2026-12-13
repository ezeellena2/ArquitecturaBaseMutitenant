using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.PublicSite;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.PublicSite;

/// <summary>
/// El directorio público hace las mismas consultas con 10 que con 100 organizaciones publicadas
/// (<c>docs/rules/rendimiento.md</c>, punto 2). Cada fila trae lo que la vuelve cara: el slug de su organización, la
/// descripción y el logo.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class DirectoryQueryCountTests(ApiFactory factory)
{
    private const int Count = 110;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [ConstantQueryRoute("GET /api/directory")]
    public async Task Directory_makes_the_same_queries_for_ten_or_one_hundred_organizations()
    {
        var recorder = new RequestSqlRecorder();
        await using var host = recorder.Attach(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var prefix = await SeedAsync();

        // La búsqueda aísla este conjunto de las páginas que dejan otras clases.
        await ConstantQueryCount.AssertAsync(recorder, "GET /api/directory",
            size => ConstantQueryCount.GetPageAsync(client, "/api/directory?search=" + Uri.EscapeDataString(prefix), size, Ct));
    }

    private async Task<string> SeedAsync()
    {
        await factory.Services.SeedDatabaseAsync(Ct);
        var prefix = "Directorio " + Guid.NewGuid().ToString("N");
        var nowUtc = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        for (var index = 1; index <= Count; index++)
        {
            var name = $"{prefix} {index:D3}";
            var tenant = Tenant.CreateBusiness(name, requiresApproval: false);
            Assert.True(tenant.SetSlug(TenantSlug.Create("directory-" + Guid.NewGuid().ToString("N")).Value).IsSuccess);
            Assert.True(tenant.Activate().IsSuccess);
            var page = PublicPage.Create();
            Assert.True(page.UpdateContent(name, "Descripción pública", Email.Create("contacto@example.test").Value,
                PhoneNumber.Create("+541145678900").Value, "Buenos Aires", "https://example.test").IsSuccess);
            Assert.True(page.SetLogo([137, 80, 78, 71, 13, 10, 26, 10, 1], "image/png").IsSuccess);
            Assert.True(page.Publish(nowUtc).IsSuccess);
            // Lo público solo lo escribe una organización activa: cada una, desde su propio alcance.
            await using var scope = factory.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant.Id, TenantKind.Business);
            var db = services.GetRequiredService<ApplicationDbContext>();
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                db.AddRange(tenant, page);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        }

        return prefix;
    }
}
