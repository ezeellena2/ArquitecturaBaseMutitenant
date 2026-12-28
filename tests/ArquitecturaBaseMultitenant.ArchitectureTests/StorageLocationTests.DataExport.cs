using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>Una tabla nueva clasificada como propia necesita una fuente de exportación o una exclusión explícita del contrato.</summary>
public sealed partial class StorageLocationTests
{
    [Fact]
    public void Each_personal_table_has_a_data_export_source_or_an_explicit_exclusion()
    {
        var sources = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["identity.AspNetUsers"] = "AccountDataExportSource",
            ["identity.LoginMethods"] = "AccountDataExportSource",
            ["identity.LoginAudits"] = "AccountDataExportSource",
            ["identity.LegalAcceptances"] = "AccountDataExportSource",
            ["tenant.TenantSettings"] = "AccountDataExportSource",
        };
        var excluded = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["identity.NotificationReads"] = "Marcas de lectura de la campana.",
            ["platform.AccountRecoveryRequests"] = "Pruebas de recuperación, incluidos contactos que pueden pertenecer a terceros.",
            ["platform.AccountRecoveryNotices"] = "Avisos de seguridad de esos pedidos.",
        };
        AddMessagingExportTables(sources, excluded);
        AddAssistantExportTables(sources, excluded);

        using var context = ArchitectureModel.CreateContext();
        var installed = context.Model.GetEntityTypes().Select(TableOf).ToHashSet(StringComparer.Ordinal);
        var personal = Located(File.ReadLines(InventoryPath).Where(line =>
            line.Split('|', StringSplitOptions.TrimEntries) is [_, _, _, _, var category, ..]
                && category.Contains("`propio`", StringComparison.Ordinal)))
            .Select(row => row.Table).Where(installed.Contains).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("identity.AspNetUsers", personal);
        Assert.Equal(personal.Order(StringComparer.Ordinal), sources.Keys.Concat(excluded.Keys).Order(StringComparer.Ordinal));
        Assert.All(excluded.Values, reason => Assert.False(string.IsNullOrWhiteSpace(reason)));
        var implementations = typeof(ApplicationDbContext).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(IAccountDataExportSource).IsAssignableFrom(type))
            .Select(type => type.Name).ToHashSet(StringComparer.Ordinal);
        Assert.All(sources.Values, source => Assert.Contains(source, implementations));
    }

    static partial void AddMessagingExportTables(Dictionary<string, string> sources, Dictionary<string, string> excluded);
    static partial void AddAssistantExportTables(Dictionary<string, string> sources, Dictionary<string, string> excluded);
}
