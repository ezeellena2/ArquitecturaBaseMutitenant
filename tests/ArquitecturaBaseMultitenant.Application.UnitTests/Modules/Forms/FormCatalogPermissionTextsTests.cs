using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormCatalogPermissionTextsTests
{
    [Fact]
    public void Catalog_management_describes_approving_assistant_proposals_in_both_languages()
    {
        var key = $"PermissionDescription.{Permissions.Forms.CatalogsManage}";
        Assert.Equal("Crear y editar catálogos, importarlos, darlos de baja y aprobar los que propone el asistente.",
            Text(CultureInfo.InvariantCulture, key));
        Assert.Equal("Create and edit catalogs, import them, deactivate them and approve the ones the assistant proposes.",
            Text(CultureInfo.GetCultureInfo("en"), key));
    }

    private static string? Text(CultureInfo culture, string key) =>
        PermissionTexts.ResourceManager.GetResourceSet(culture, createIfNotExists: true, tryParents: false)?.GetString(key);
}
