using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormCatalogProposalTests
{
    [Fact]
    public void A_proposal_is_editable_and_only_approval_activates_it()
    {
        var origin = new FormCatalogProposal(Guid.CreateVersion7(), FormCatalogProposalChannel.Home,
            new DateTime(2026, 12, 12, 10, 30, 0, DateTimeKind.Utc));
        var catalog = FormCatalog.CreateManual("Proveedores", null, FormCatalogValueType.Text, origin);

        Assert.True(catalog.IsPendingProposal);
        Assert.False(catalog.IsActive);
        Assert.True(catalog.EnsureItemsCanChange().IsSuccess);
        Assert.Equal(FormCatalogErrors.ApprovalPendingCode, catalog.Reactivate().Error.Code);
        Assert.False(catalog.IsActive);

        Assert.True(catalog.Approve().IsSuccess);
        Assert.Equal(FormCatalogProposalState.Approved, catalog.ProposalState);
        Assert.Equal(origin, FormCatalogProposal.FromJson(catalog.Proposal!));
        Assert.True(catalog.IsActive);
        Assert.Equal(FormCatalogErrors.NotProposedCode, catalog.Approve().Error.Code);
        catalog.Deactivate();
        Assert.Equal(FormCatalogErrors.NotProposedCode, catalog.DiscardProposal().Error.Code);
        Assert.True(catalog.Reactivate().IsSuccess);
    }

    [Fact]
    public void An_ordinary_catalog_has_no_proposal_and_keeps_the_existing_item_rules()
    {
        var catalog = FormCatalog.CreateManual("Proveedores", null, FormCatalogValueType.Text);

        Assert.Null(catalog.ProposalState);
        Assert.Null(catalog.Proposal);
        Assert.True(catalog.IsActive);
        Assert.Equal(FormCatalogErrors.NotProposedCode, catalog.DiscardProposal().Error.Code);
        catalog.Deactivate();
        Assert.Equal(FormCatalogErrors.InactiveCode, catalog.EnsureItemsCanChange().Error.Code);
    }
}
