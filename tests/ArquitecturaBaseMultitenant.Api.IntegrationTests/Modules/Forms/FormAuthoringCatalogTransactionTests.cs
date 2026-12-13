using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormAuthoringCatalogTransactionTests(ApiFactory factory)
{
    [Fact]
    public async Task A_rejected_catalog_never_persists_when_the_calling_conversation_commits_its_reply()
    {
        var ct = TestContext.Current.CancellationToken;
        var (browser, organization, owner) = await FormsTestData.BusinessAsync(factory, "Rechazo de autoría");
        using var client = browser;
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(organization);
        var catalogName = "Catálogo rechazado";
        var request = new CreateFormCatalogRequest(catalogName, null, FormCatalogSource.Manual,
            null, [new(null, "primera", "MISMO", "Primera", null, null, true),
                new(null, "segunda", "MISMO", "Segunda", null, null, true)], null, null, null, []);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var catalog = await services.GetRequiredService<FormCatalogCreator>().CreateAsync(request,
                new FormCatalogProposal(owner, FormCatalogProposalChannel.WhatsApp, now), token);
            Assert.True(catalog.IsFailure);
            // La entrada confirma la respuesta fija que explica el rechazo del ayudante.
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);

        Assert.True(result.IsSuccess);
        Assert.False(await services.GetRequiredService<ApplicationDbContext>().Set<FormCatalog>()
            .AsNoTracking().AnyAsync(row => row.Name == catalogName, ct));
    }
}
