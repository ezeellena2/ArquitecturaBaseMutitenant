using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

/// <summary>Lo que la carpeta cuida sola, sin servicio: nombre, ícono, dos niveles y clave del sistema.</summary>
public sealed class FormFolderTests
{
    [Fact]
    public void Create_root_defaults_to_folder_emoji_and_sets_level_flags()
    {
        var result = FormFolder.Create(null, "  Ventas   Norte  ");

        Assert.True(result.IsSuccess);
        Assert.True(result.Value.IsRoot);
        Assert.Null(result.Value.ParentFolderId);
        Assert.Null(result.Value.ParentIsRoot);
        Assert.Equal("Ventas   Norte", result.Value.Name);
        Assert.Equal("VENTAS NORTE", result.Value.NameNormalized);
        Assert.Null(result.Value.Icon);
        Assert.Equal(FormIcon.Folder, result.Value.ShownIcon);
    }

    [Fact]
    public void Create_subfolder_sets_parent_root_constraint_and_allows_custom_emoji()
    {
        var parentId = Guid.NewGuid();
        var result = FormFolder.Create(parentId, "Visitas", "🚚");

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.IsRoot);
        Assert.Equal(parentId, result.Value.ParentFolderId);
        Assert.True(result.Value.ParentIsRoot);
        Assert.Equal("🚚", result.Value.Icon);
        Assert.Equal("🚚", result.Value.ShownIcon);
    }

    [Fact]
    public void Create_rejects_invalid_emoji_and_blank_or_oversized_name()
    {
        Assert.Equal(FormFolderErrors.IconInvalidCode, FormFolder.Create(null, "Ventas", "abc").Error.Code);
        Assert.True(FormFolder.Create(null, "   ").IsFailure);
        Assert.True(FormFolder.Create(null, new string('a', FormsTextLimits.FolderName + 1)).IsFailure);
    }

    [Theory]
    [InlineData("arca", true)]
    [InlineData("arca.v1-2026", true)]
    [InlineData("", false)]
    [InlineData("ARCA", false)]
    [InlineData("arca 2", false)]
    [InlineData("árca", false)]
    [InlineData(null, false)]
    public void A_system_key_has_only_lowercase_letters_digits_dots_and_hyphens(string? key, bool valid) =>
        Assert.Equal(valid, FormFolder.IsValidSystemKey(key));

    [Fact]
    public void A_system_key_fits_its_column_and_belongs_to_one_root()
    {
        Assert.True(FormFolder.IsValidSystemKey(new string('a', FormsTextLimits.FolderSystemKey)));
        Assert.False(FormFolder.IsValidSystemKey(new string('a', FormsTextLimits.FolderSystemKey + 1)));
        Assert.Throws<ArgumentException>(() => FormFolder.Create(null, "ARCA", systemKey: "ARCA"));
        Assert.Throws<ArgumentException>(() => FormFolder.Create(Guid.NewGuid(), "ARCA", systemKey: "arca"));

        var root = FormFolder.Create(null, "ARCA").Value;
        Assert.Throws<InvalidOperationException>(() => root.AssignSystemKey("ARCA"));
        root.AssignSystemKey("arca");
        Assert.Throws<InvalidOperationException>(() => root.AssignSystemKey("nexo"));
        Assert.Equal("arca", root.SystemKey);
    }

    [Fact]
    public void MoveTo_rejects_self_parent_and_system_folders()
    {
        var folder = FormFolder.Create(null, "Ventas").Value;
        Assert.Equal(FormFolderErrors.CannotMoveIntoSelfCode, folder.MoveTo(folder.Id, null, replaceIcon: false).Error.Code);

        var system = FormFolder.Create(null, "ARCA", "🧾", systemKey: "arca.standards").Value;
        Assert.Equal(FormFolderErrors.SystemProtectedCode, system.MoveTo(Guid.NewGuid(), null, replaceIcon: false).Error.Code);
        Assert.True(system.Update("Comprobantes ARCA", "📑", replaceIcon: true).IsSuccess);
        Assert.Equal("Comprobantes ARCA", system.Name);
        Assert.Equal("📑", system.ShownIcon);
    }
}
