using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormPersonDataDefinitionTests
{
    private static readonly Guid Zones = Guid.CreateVersion7();

    private static FormPersonDataDefinition Text(string name, List<FormPersonDataDefinition> organization, string? key = null)
    {
        var created = FormPersonDataDefinition.Create(name, key, FormPersonDataType.Text, null, organization);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
        organization.Add(created.Value);
        return created.Value;
    }

    private static List<FormPersonDataDefinition> Organization(int active, int inactive = 0)
    {
        var organization = new List<FormPersonDataDefinition>();
        for (var number = 1; number <= inactive; number++) Text($"De baja {number}", organization).Deactivate();
        for (var number = 1; number <= active; number++) Text($"Dato {number}", organization);
        return organization;
    }

    [Fact]
    public void Twenty_active_items_fill_the_organization_and_the_inactive_ones_do_not_count()
    {
        var full = Organization(active: FormPersonDataDefinition.MaxActive);
        Assert.Equal(20, FormPersonDataDefinition.MaxActive);
        Assert.Equal(FormPersonDataErrors.TooMany, FormPersonDataDefinition.Create("Zona", null, FormPersonDataType.Text, null, full).Error);

        // Los dados de baja no ocupan lugar: con 19 activos y 5 de baja entra uno más, y el siguiente ya no.
        var withInactive = Organization(active: 19, inactive: 5);
        var twentieth = Text("Zona", withInactive);
        Assert.True(twentieth.IsActive);
        Assert.Equal(FormPersonDataErrors.TooMany,
            FormPersonDataDefinition.Create("Rubro", null, FormPersonDataType.Text, null, withInactive).Error);

        // Dar de baja libera su lugar, y reactivar uno con 20 activos también choca con el tope.
        twentieth.Deactivate();
        var replacement = Text("Rubro", withInactive);
        Assert.Equal(FormPersonDataErrors.TooMany, twentieth.Reactivate(withInactive).Error);
        Assert.False(twentieth.IsActive);
        replacement.Deactivate();
        Assert.True(twentieth.Reactivate(withInactive).IsSuccess);
        Assert.True(twentieth.IsActive);

        // Reactivar uno que ya está activo no cuenta dos veces.
        Assert.True(twentieth.Reactivate(withInactive).IsSuccess);
    }

    [Theory]
    [InlineData("Zona", "zona")]
    [InlineData("  Zona de entrega  ", "zona_de_entrega")]
    [InlineData("Región Ñandú", "region_nandu")]
    [InlineData("2024 · Ventas", "campo_2024_ventas")]
    public void The_key_is_born_from_the_name_when_it_does_not_come(string name, string key)
    {
        var item = Text(name, []);

        Assert.Equal(key, item.Key);
        Assert.Equal(name.Trim(), item.Name);
    }

    [Theory]
    [InlineData("Zona")]
    [InlineData("1zona")]
    [InlineData("_zona")]
    [InlineData("zo-na")]
    [InlineData("zona ")]
    [InlineData("zóna")]
    [InlineData("")]
    [InlineData("a12345678901234567890123456789012345678901")]
    public void A_key_without_its_format_is_rejected(string key) =>
        Assert.Equal(FormPersonDataErrors.KeyInvalid,
            FormPersonDataDefinition.Create("Zona", key, FormPersonDataType.Text, null, []).Error);

    [Fact]
    public void A_written_key_up_to_forty_characters_is_kept_as_written()
    {
        var key = "z" + new string('9', 38) + "_";

        Assert.Equal(key, Text("Zona", [], key).Key);
        Assert.Equal("zona_norte", Text("Zona", [], "zona_norte").Key);
    }

    [Fact]
    public void A_repeated_key_or_name_is_rejected_also_against_an_inactive_item()
    {
        var organization = new List<FormPersonDataDefinition>();
        Text("Zona", organization).Deactivate();

        Assert.Equal(FormPersonDataErrors.KeyDuplicate,
            FormPersonDataDefinition.Create("Zona de entrega", "zona", FormPersonDataType.Text, null, organization).Error);
        // La clave que nace del nombre también se compara: «Zona!» da «zona».
        Assert.Equal(FormPersonDataErrors.KeyDuplicate,
            FormPersonDataDefinition.Create("Zona!", null, FormPersonDataType.Text, null, organization).Error);
        // El nombre no distingue mayúsculas, espacios en los extremos ni la forma Unicode.
        Assert.Equal(FormPersonDataErrors.NameDuplicate,
            FormPersonDataDefinition.Create("  ZONA ", "otra", FormPersonDataType.Text, null, organization).Error);
        Assert.Equal(FormPersonDataErrors.NameDuplicate,
            Text("Región", organization).Change("ZONA", FormPersonDataType.Text, null, organization).Error);
    }

    [Fact]
    public void The_key_stays_fixed_when_the_item_is_saved_again()
    {
        var organization = new List<FormPersonDataDefinition>();
        var item = Text("Zona", organization);

        Assert.True(item.Change("Región de reparto", FormPersonDataType.Catalog, Zones, organization).IsSuccess);
        item.Deactivate();
        Assert.True(item.Reactivate(organization).IsSuccess);

        Assert.Equal("zona", item.Key);
        Assert.Equal(("Región de reparto", FormPersonDataType.Catalog, Zones), (item.Name, item.Type, item.CatalogId));
        Assert.False(typeof(FormPersonDataDefinition).GetProperty(nameof(FormPersonDataDefinition.Key))!.SetMethod!.IsPublic);
        // Guardarlo con su mismo nombre no choca consigo mismo.
        Assert.True(item.Change("Región de reparto", FormPersonDataType.Catalog, Zones, organization).IsSuccess);
    }

    [Fact]
    public void A_catalog_item_needs_its_source_and_a_text_item_has_none()
    {
        Assert.Equal(FormPersonDataErrors.SourceInvalid,
            FormPersonDataDefinition.Create("Zona", null, FormPersonDataType.Catalog, null, []).Error);
        Assert.Equal(FormPersonDataErrors.SourceInvalid,
            FormPersonDataDefinition.Create("Zona", null, FormPersonDataType.Catalog, Guid.Empty, []).Error);
        Assert.Equal(FormPersonDataErrors.SourceInvalid,
            FormPersonDataDefinition.Create("Zona", null, FormPersonDataType.Text, Zones, []).Error);
        Assert.Equal(FormPersonDataErrors.SourceInvalid,
            FormPersonDataDefinition.Create("Zona", null, (FormPersonDataType)7, null, []).Error);

        var organization = new List<FormPersonDataDefinition>();
        var item = Text("Zona", organization);
        Assert.Equal(FormPersonDataErrors.SourceInvalid, item.Change("Zona", FormPersonDataType.Text, Zones, organization).Error);
        Assert.Equal((FormPersonDataType.Text, (Guid?)null), (item.Type, item.CatalogId));
    }

    [Fact]
    public void Changing_the_type_or_the_catalog_is_what_changes_the_source()
    {
        var organization = new List<FormPersonDataDefinition>();
        var created = FormPersonDataDefinition.Create("Zona", null, FormPersonDataType.Catalog, Zones, organization);
        var item = created.Value;

        Assert.False(item.ChangesSource(FormPersonDataType.Catalog, Zones));
        Assert.True(item.ChangesSource(FormPersonDataType.Catalog, Guid.CreateVersion7()));
        Assert.True(item.ChangesSource(FormPersonDataType.Text, null));
    }

    [Fact]
    public void It_is_tenant_owned_audited_versioned_and_takes_the_next_position()
    {
        var organization = Organization(active: 2, inactive: 1);
        var item = Text("Zona", organization);

        Assert.Equal(3, item.Position);
        Assert.True(item.IsActive);
        Assert.Equal(IdentifierNormalizer.NormalizeKey("Zona"), item.NameNormalized);
        Assert.IsAssignableFrom<ITenantOwned>(item);
        Assert.IsAssignableFrom<IAuditable>(item);
        Assert.IsAssignableFrom<IVersioned>(item);
    }
}
