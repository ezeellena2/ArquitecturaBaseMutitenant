using System.Globalization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// La parte compartida (<c>engagement</c>) de KAN-123, la única tabla grande con la política de las partes: una copia de
/// <c>WhatsAppConversationLinks</c> con sus índices (<see cref="RlsPlanProbe"/>), 200.000 filas de 50 organizaciones y
/// 2.000 personas. La bandeja y el total de la persona, y el total de la organización, llevan el tenant activo a los dos
/// índices de la política (<c>BitmapOr</c>) y no leen ni una fila ajena, también sin el filtro de EF.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppConversationLinkRlsPlanTests(ApiFactory factory, ITestOutputHelper output)
{
    private const int LinkCount = 200_000;
    private const int OrganizationCount = 50;
    private const int ConsumerCount = 2_000;
    private const int LinksPerConsumer = LinkCount / ConsumerCount;
    private const int LinksPerOrganization = LinkCount / OrganizationCount;

    [Fact]
    public async Task Inbox_and_counts_under_the_parties_policy_alone_use_both_indexes_without_reading_foreign_links()
    {
        var ct = TestContext.Current.CancellationToken;
        var links = $"RlsPlanLinks_{Guid.NewGuid().ToString("N")[..12]}";

        await using var admin = new NpgsqlConnection(factory.AdminConnectionString);
        await admin.OpenAsync(ct);

        try
        {
            var indexes = await RlsPlanProbe.CopyTableAsync(admin, Schemas.Engagement, "WhatsAppConversationLinks", links, ct);
            await SeedAsync(admin, links, ct);

            await using (var consumer = await RuntimeRoleConnection.OpenAsync(
                factory.RuntimeConnectionString, Party(2, 1), ct))
            {
                // La bandeja de la persona como la pide WhatsAppConversationLinkReader.ListAsync, con el filtro de EF y sin él.
                var withEfFilter = await RlsPlanProbe.ExplainAsync(consumer, "engagement.consumer_inbox_with_ef_filter", links, indexes, $"""
                    SELECT "Id", "BusinessTenantId", "LastMessageAtUtc" FROM "{Schemas.Engagement}"."{links}"
                    WHERE ("ConsumerTenantId" = @tenant OR "BusinessTenantId" = @tenant)
                    ORDER BY COALESCE("LastMessageAtUtc", "LinkedAtUtc") DESC, "Id" DESC
                    LIMIT 20
                    """, ct, ("tenant", Party(2, 1)));
                Measure(withEfFilter, policyReachesIndex: false, LinksPerConsumer);

                var inbox = await RlsPlanProbe.ExplainAsync(consumer, "engagement.consumer_inbox", links, indexes, $"""
                    SELECT "Id", "BusinessTenantId", "LastMessageAtUtc" FROM "{Schemas.Engagement}"."{links}"
                    ORDER BY COALESCE("LastMessageAtUtc", "LinkedAtUtc") DESC, "Id" DESC
                    LIMIT 20
                    """, ct);
                Measure(inbox, policyReachesIndex: true, LinksPerConsumer);

                var total = await RlsPlanProbe.ExplainAsync(consumer, "engagement.consumer_count", links, indexes,
                    $"""SELECT count(*) FROM "{Schemas.Engagement}"."{links}" """, ct);
                Measure(total, policyReachesIndex: true, LinksPerConsumer);
            }

            await using (var business = await RuntimeRoleConnection.OpenAsync(
                factory.RuntimeConnectionString, Party(1, 1), ct))
            {
                var inbox = await RlsPlanProbe.ExplainAsync(business, "engagement.business_inbox", links, indexes, $"""
                    SELECT "Id", "ConsumerTenantId", "LastMessageAtUtc" FROM "{Schemas.Engagement}"."{links}"
                    ORDER BY COALESCE("LastMessageAtUtc", "LinkedAtUtc") DESC, "Id" DESC
                    LIMIT 20
                    """, ct);
                Measure(inbox, policyReachesIndex: true, LinksPerOrganization);

                var total = await RlsPlanProbe.ExplainAsync(business, "engagement.business_count", links, indexes,
                    $"""SELECT count(*) FROM "{Schemas.Engagement}"."{links}" """, ct);
                Measure(total, policyReachesIndex: true, LinksPerOrganization);
            }
        }
        finally
        {
            await using var drop = new NpgsqlCommand(
                $"""DROP TABLE IF EXISTS "{Schemas.Engagement}"."{links}";""", admin);
            await drop.ExecuteNonQueryAsync(ct);
        }
    }

    private void Measure(RlsPlan plan, bool policyReachesIndex, int maxRowsTouched)
    {
        output.WriteLine(plan.Summary);
        if (policyReachesIndex) plan.AssertPolicyReachesIndex();
        plan.AssertBounded(maxRowsTouched);
    }

    /// <summary>Ids fijos: grupo 1 las organizaciones, grupo 2 las personas.</summary>
    private static Guid Party(int group, int index) =>
        Guid.Parse(string.Create(CultureInfo.InvariantCulture, $"{group:D8}-0000-0000-0000-{index:D12}"));

    private static async Task SeedAsync(NpgsqlConnection admin, string links, CancellationToken ct)
    {
        var seed = $"""
            INSERT INTO "{Schemas.Engagement}"."{links}"
                ("Id", "AccountId", "BusinessTenantId", "ChatId", "ConsumerTenantId", "CreatedAtUtc", "DisplayNumber",
                 "LastMessageAtUtc", "LinkedAtUtc", "OrganizationName")
            SELECT
                gen_random_uuid(),
                gen_random_uuid(),
                ('00000001-0000-0000-0000-' || lpad(((series - 1) % {OrganizationCount} + 1)::text, 12, '0'))::uuid,
                gen_random_uuid(),
                ('00000002-0000-0000-0000-' || lpad(((series - 1) % {ConsumerCount} + 1)::text, 12, '0'))::uuid,
                TIMESTAMPTZ '2026-01-01T00:00:00Z' + make_interval(secs => series),
                '+5491100000000',
                -- Uno de cada diez sin mensajes todavía: la bandeja ordena por el vínculo.
                CASE WHEN series % 10 = 0 THEN NULL ELSE TIMESTAMPTZ '2026-01-02T00:00:00Z' + make_interval(secs => series) END,
                TIMESTAMPTZ '2026-01-01T00:00:00Z' + make_interval(secs => series),
                'Organización'
            FROM generate_series(1, {LinkCount}) AS series;

            {RlsSql.EnablePartiesRls(Schemas.Engagement, links)}

            GRANT SELECT, INSERT, UPDATE, DELETE ON "{Schemas.Engagement}"."{links}" TO mt_app;

            ANALYZE "{Schemas.Engagement}"."{links}";
            """;

        await using var populate = new NpgsqlCommand(seed, admin);
        await populate.ExecuteNonQueryAsync(ct);
    }
}
