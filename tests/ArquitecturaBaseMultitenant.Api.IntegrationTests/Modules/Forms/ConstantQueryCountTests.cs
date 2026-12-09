using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class ConstantQueryCountTests(ApiFactory factory)
{
    [Fact]
    public async Task Catalog_form_and_record_lists_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var fixture = new FormListQueryFixture(factory);
        await fixture.SeedAsync(factory, ct);

        foreach (var list in fixture.Lists)
        {
            // Calienta las lecturas de permisos y módulos antes de medir la página.
            await fixture.AssertPageAsync(list, 10, ct);
            fixture.TakeReads();

            await fixture.AssertPageAsync(list, 10, ct);
            var small = fixture.TakeReads().Length;
            await fixture.AssertPageAsync(list, 100, ct);
            var large = fixture.TakeReads().Length;

            Assert.True(small > 0 && small == large, $"{list.Path}: 10 filas hicieron {small} lecturas y 100 hicieron {large}.");
        }
    }
}
