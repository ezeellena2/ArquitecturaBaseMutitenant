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
            var small = fixture.TakeReads();
            await fixture.AssertPageAsync(list, 100, ct);
            var large = fixture.TakeReads();

            Assert.True(small.Length > 0 && small.Length == large.Length,
                $"{list.Path}: 10 filas hicieron {small.Length} lecturas y 100 hicieron {large.Length}.");
            if (list.Table == "FormRecords")
            {
                AssertOneFileRead(small, 10);
                AssertOneFileRead(large, 100);
            }
        }
    }

    [Fact]
    public async Task Entry_reads_a_constant_number_of_queries_for_one_or_twelve_manual_catalogs()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var fixture = new FormListQueryFixture(factory);
        var (small, large) = await fixture.SeedEntryFormsAsync(factory, ct);
        await fixture.AssertEntryAsync(small, 1, ct);
        fixture.TakeReads();

        await fixture.AssertEntryAsync(small, 1, ct);
        var smallReads = fixture.TakeReads();
        await fixture.AssertEntryAsync(large, 12, ct);
        var largeReads = fixture.TakeReads();

        Assert.True(smallReads.Length > 0 && smallReads.Length == largeReads.Length,
            $"Un catálogo hizo {smallReads.Length} lecturas y 12 hicieron {largeReads.Length}.");
        Assert.Single(largeReads, read => read.Sql.Contains("jsonb_to_recordset", StringComparison.Ordinal));
        Assert.Single(largeReads, read => read.Sql.Contains("\"FormCatalogItems\"", StringComparison.Ordinal)
            && !read.Sql.Contains("jsonb_to_recordset", StringComparison.Ordinal));
    }

    private static void AssertOneFileRead(FormListQueryFixture.Read[] reads, int pageSize)
    {
        var files = Assert.Single(reads, read => read.Sql.Contains("\"FormRecordFiles\"", StringComparison.Ordinal));
        var ids = Assert.Single(files.Parameters.Select(parameter => parameter.Value).OfType<Guid[]>());
        Assert.Equal(pageSize, ids.Length);
        Assert.DoesNotContain(@"""StorageKey""", files.Sql, StringComparison.Ordinal);
    }
}
