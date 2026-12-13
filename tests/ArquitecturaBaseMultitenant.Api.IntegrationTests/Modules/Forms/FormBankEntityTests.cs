using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormBankEntityTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Official_banks_are_seeded_globally_and_name_requires_a_unique_match()
    {
        using var scope = factory.Services.CreateScope();
        var reader = scope.ServiceProvider.GetRequiredService<IFormBankEntityReader>();
        var ct = TestContext.Current.CancellationToken;
        await factory.Services.SeedDatabaseAsync(ct);

        var bank = Assert.IsType<FormBankEntityRow>(await reader.FindAsync("011", ct));
        Assert.Contains("NACION", bank.Name, StringComparison.Ordinal);
        Assert.Equal(bank, await reader.FindUniqueNameAsync("Banco Nación", ct));
        Assert.Null(await reader.FindUniqueNameAsync("Banco", ct));
        Assert.Null(await reader.FindAsync("000", ct));
    }
}
