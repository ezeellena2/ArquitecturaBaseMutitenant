using System.Globalization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>
/// Listados grandes bajo las políticas de <see cref="RlsSql"/>, medidos con <c>EXPLAIN (ANALYZE, BUFFERS)</c> como
/// <c>mt_app</c> sobre copias de tablas reales con sus índices (<see cref="RlsPlanProbe"/>, KAN-123). Ninguna consulta
/// filtra a mano por organización: lo que se mide es lo que hace la política sola.
/// <list type="bullet">
/// <item><c>tenant</c> (copia de <c>AuditEntries</c>, 50.000 filas de 50 organizaciones): la página y el total de una
/// organización llevan el tenant activo como condición del índice y no leen ni una fila ajena.</item>
/// <item><c>public_site</c> (copia de <c>PublicPages</c>, 200.000 organizaciones, la mitad publicada): la rama «publicado»
/// de la política no es selectiva, así que no puede llevar el tenant al índice; la página del directorio y la del dueño
/// recorren en orden el índice <c>(Name, Id)</c> con la política como filtro y leen pocas filas. Lo del propio dueño (su
/// ficha) lo filtra siempre la app por <c>BusinessTenantId</c>, con el índice único.</item>
/// </list>
/// La búsqueda del directorio no entra: el <c>LIKE</c> sobre <c>f_unaccent(lower("Name"))</c> no es leakproof, así que bajo
/// la RLS el planificador no lo lleva al índice de trigramas (que sin RLS sí usa) y recorre la tabla entera.
/// La parte compartida (<c>engagement</c>) es del módulo WhatsApp: <c>WhatsAppConversationLinkRlsPlanTests</c>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class RlsQueryPlanTests(ApiFactory factory, ITestOutputHelper output)
{
    private const int OrganizationCount = 50;
    private const int AuditEntriesPerOrganization = 1_000;
    private const int PublicPageCount = 200_000;
    /// <summary>Una página de 20 en un listado público: alcanza con leer unas 40 filas, la mitad sin publicar.</summary>
    private const int PublicPageReadLimit = 100;

    [Fact]
    public async Task Large_private_and_public_listings_under_rls_alone_use_the_real_indexes_without_reading_foreign_rows()
    {
        var ct = TestContext.Current.CancellationToken;
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var audit = $"RlsPlanAudit_{suffix}";
        var pages = $"RlsPlanPages_{suffix}";
        var organization = Organization(1);

        await using var admin = new NpgsqlConnection(factory.AdminConnectionString);
        await admin.OpenAsync(ct);

        try
        {
            var auditIndexes = await RlsPlanProbe.CopyTableAsync(admin, Schemas.Tenant, "AuditEntries", audit, ct);
            var pageIndexes = await RlsPlanProbe.CopyTableAsync(admin, Schemas.PublicSite, "PublicPages", pages, ct);
            await SeedAsync(admin, audit, pages, ct);

            await using (var business = await RuntimeRoleConnection.OpenAsync(
                factory.RuntimeConnectionString, organization, ct))
            {
                // La auditoría de la organización (OrganizationAuditReader): la página más nueva y el total.
                var page = await RlsPlanProbe.ExplainAsync(business, "tenant.audit_page", audit, auditIndexes, $"""
                    SELECT "Id", "OccurredAtUtc", "Action" FROM "{Schemas.Tenant}"."{audit}"
                    ORDER BY "OccurredAtUtc" DESC, "Id" DESC
                    LIMIT 20
                    """, ct);
                Measure(page, policyReachesIndex: true, AuditEntriesPerOrganization);

                var total = await RlsPlanProbe.ExplainAsync(business, "tenant.audit_count", audit, auditIndexes,
                    $"""SELECT count(*) FROM "{Schemas.Tenant}"."{audit}" """, ct);
                Measure(total, policyReachesIndex: true, AuditEntriesPerOrganization);

                // El dueño ve lo publicado y su borrador: la misma página del directorio, sin barrer la tabla.
                var owner = await RlsPlanProbe.ExplainAsync(business, "public_site.owner_directory_page", pages, pageIndexes, $"""
                    SELECT "BusinessTenantId", "Id", "Name" FROM "{Schemas.PublicSite}"."{pages}"
                    ORDER BY "Name", "Id"
                    LIMIT 20
                    """, ct);
                Measure(owner, policyReachesIndex: false, PublicPageReadLimit);
            }

            await using (var anonymous = await RuntimeRoleConnection.OpenAsync(
                factory.RuntimeConnectionString, tenantId: null, ct))
            {
                // El directorio público (DirectoryReader): la primera página, con lo publicado que deja la política.
                var directory = await RlsPlanProbe.ExplainAsync(anonymous, "public_site.anonymous_directory_page", pages, pageIndexes, $"""
                    SELECT "BusinessTenantId", "Id", "Name" FROM "{Schemas.PublicSite}"."{pages}"
                    ORDER BY "Name", "Id"
                    LIMIT 20
                    """, ct);
                Measure(directory, policyReachesIndex: false, PublicPageReadLimit);
            }
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"""
                DROP TABLE IF EXISTS "{Schemas.Tenant}"."{audit}";
                DROP TABLE IF EXISTS "{Schemas.PublicSite}"."{pages}";
                """, admin);
            await drop.ExecuteNonQueryAsync(ct);
        }
    }

    private void Measure(RlsPlan plan, bool policyReachesIndex, int maxRowsTouched)
    {
        output.WriteLine(plan.Summary);
        if (policyReachesIndex) plan.AssertPolicyReachesIndex();
        plan.AssertBounded(maxRowsTouched);
    }

    /// <summary>Organizaciones con id fijo, así la organización 1 de la auditoría es la dueña de la página 1.</summary>
    private static Guid Organization(int index) =>
        Guid.Parse(string.Create(CultureInfo.InvariantCulture, $"00000001-0000-0000-0000-{index:D12}"));

    /// <summary>El mismo id de <see cref="Organization"/>, calculado en SQL para cada fila.</summary>
    private static string OrganizationSql(string index) =>
        $"('00000001-0000-0000-0000-' || lpad(({index})::text, 12, '0'))::uuid";

    private static async Task SeedAsync(NpgsqlConnection admin, string audit, string pages, CancellationToken ct)
    {
        var seed = $"""
            INSERT INTO "{Schemas.Tenant}"."{audit}"
                ("TenantId", "Id", "Action", "ActorId", "ActorKind", "Changes", "EntityId", "EntityType", "OccurredAtUtc")
            SELECT
                {OrganizationSql($"(series - 1) % {OrganizationCount} + 1")},
                gen_random_uuid(), 'Updated', NULL, 'User', jsonb_build_object(), gen_random_uuid(), 'Role',
                TIMESTAMPTZ '2026-01-01T00:00:00Z' + make_interval(secs => series)
            FROM generate_series(1, {OrganizationCount * AuditEntriesPerOrganization}) AS series;

            -- Una ficha por organización, como el índice único real; publicadas las pares. El nombre es un hash fijo,
            -- así las publicadas y los borradores se mezclan en el orden del directorio.
            INSERT INTO "{Schemas.PublicSite}"."{pages}" ("BusinessTenantId", "Id", "IsPublished", "Name")
            SELECT
                {OrganizationSql("series")},
                gen_random_uuid(),
                (series % 2) = 0,
                'Negocio ' || md5(series::text)
            FROM generate_series(1, {PublicPageCount}) AS series;

            {RlsSql.EnableTenantRls(Schemas.Tenant, audit)}
            {RlsSql.EnablePublicRls(Schemas.PublicSite, pages)}

            GRANT SELECT, INSERT, UPDATE, DELETE ON "{Schemas.Tenant}"."{audit}" TO mt_app;
            GRANT SELECT, INSERT, UPDATE, DELETE ON "{Schemas.PublicSite}"."{pages}" TO mt_app;

            ANALYZE "{Schemas.Tenant}"."{audit}";
            ANALYZE "{Schemas.PublicSite}"."{pages}";
            """;

        await using var populate = new NpgsqlCommand(seed, admin);
        await populate.ExecuteNonQueryAsync(ct);
    }
}
