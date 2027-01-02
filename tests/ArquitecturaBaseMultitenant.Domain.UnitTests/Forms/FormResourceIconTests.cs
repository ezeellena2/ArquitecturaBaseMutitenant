using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

/// <summary>El emoji identifica el recurso sin editar su contenido ni reactivar una baja.</summary>
public sealed class FormResourceIconTests
{
    private readonly FormDefinition form = FormDefinition.Create("Visita", "VIS", FormAudience.Both, "Enviar", [], []).Value;
    private readonly FormCatalog catalog = FormCatalog.CreateManual("Talles", null, FormCatalogValueType.Text);

    [Fact]
    public void Changing_or_removing_an_icon_preserves_the_resource_and_its_content()
    {
        var state = FormDefinitionState.Create(form.Id);
        var original = (form.Id, form.Name, form.Prefix, form.Draft, catalog.Id, catalog.Name, catalog.FieldsJson, catalog.Presentation);
        Assert.Null(form.Icon);
        Assert.Null(catalog.Icon);
        foreach (var icon in new string?[] { "👩🏽‍💻", "📁", "📁", null })
        {
            Assert.True(form.ChangeIcon(state, icon).IsSuccess);
            Assert.True(catalog.ChangeIcon(icon).IsSuccess);
            Assert.Equal(icon, form.Icon);
            Assert.Equal(icon, catalog.Icon);
            Assert.Equal(original, (form.Id, form.Name, form.Prefix, form.Draft, catalog.Id, catalog.Name, catalog.FieldsJson, catalog.Presentation));
        }
    }

    [Fact]
    public void A_pending_proposal_cannot_be_decorated_before_approval()
    {
        var proposal = new FormCatalogProposal(Guid.CreateVersion7(), FormCatalogProposalChannel.Home,
            new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc));
        var pending = FormCatalog.CreateManual("Talles", null, FormCatalogValueType.Text, proposal);

        Assert.Equal(FormCatalogErrors.ApprovalPendingCode, pending.ChangeIcon("✅").Error.Code);
        Assert.Null(pending.Icon);
        Assert.True(pending.IsPendingProposal);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("Visita")]
    [InlineData("✅✅")]
    [InlineData("✅\n")]
    [InlineData("👩‍👩‍👩‍👩‍👩‍👩‍👩‍👩‍👩‍👩‍👩‍👩")]
    public void An_invalid_icon_preserves_the_previous_choice(string invalid)
    {
        var state = FormDefinitionState.Create(form.Id);
        Assert.True(form.ChangeIcon(state, "✅").IsSuccess);
        Assert.True(catalog.ChangeIcon("✅").IsSuccess);
        Assert.Equal(FormIconErrors.InvalidCode, form.ChangeIcon(state, invalid).Error.Code);
        Assert.Equal(FormIconErrors.InvalidCode, catalog.ChangeIcon(invalid).Error.Code);
        Assert.Equal("✅", form.Icon);
        Assert.Equal("✅", catalog.Icon);
    }

    [Fact]
    public void Neither_a_different_state_nor_a_deactivated_resource_can_be_used()
    {
        var state = FormDefinitionState.Create(form.Id);
        state.Activate(Guid.CreateVersion7());
        Assert.True(form.ChangeIcon(state, "✅").IsSuccess);
        Assert.True(catalog.ChangeIcon("✅").IsSuccess);
        Assert.True(state.Deactivate(Guid.CreateVersion7(), new DateTime(2027, 1, 1, 12, 0, 0, DateTimeKind.Utc)).IsSuccess);
        catalog.Deactivate();

        Assert.True(form.ChangeIcon(FormDefinitionState.Create(Guid.CreateVersion7()), null).IsFailure);
        Assert.Equal(FormDefinitionErrors.AlreadyDeactivatedCode, form.ChangeIcon(state, null).Error.Code);
        Assert.Equal(FormCatalogErrors.InactiveCode, catalog.ChangeIcon(null).Error.Code);
        Assert.Equal("✅", form.Icon);
        Assert.Equal("✅", catalog.Icon);
    }
}
