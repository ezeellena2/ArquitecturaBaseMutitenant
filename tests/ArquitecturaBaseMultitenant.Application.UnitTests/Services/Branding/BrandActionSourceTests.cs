using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Services.Branding;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Application.Validation.Branding;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Branding;

/// <summary>El editor y MCP parten de la versión real de la marca activa y solo reemplazan las elecciones nombradas.</summary>
public sealed class BrandActionSourceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly OrganizationBrandColorsResponse Colors = new("#056677", "#000000", null, "#CCCCCC", null, "#FFCDEE");
    private readonly FakeTenantContext _tenant = new() { TenantId = Guid.CreateVersion7(), TenantKind = TenantKind.Business };
    private readonly Reader _reader = new();

    private OrganizationBrandActionSource Source => new(_reader, _tenant, [new UpdateOrganizationBrandRequestValidator()]);

    [Fact]
    public async Task A_single_change_keeps_omitted_choices_and_the_version_given_by_the_client()
    {
        var source = Source;
        var action = Assert.Single(source.Definitions);
        Assert.Equal("brand.edit@1", action.Key);
        Assert.Equal(AssistantActionConfirmIn.Screen, action.ConfirmIn);
        var draft = new AssistantActionDraft(action, null, [Field("primary", "#ffd400")])
        {
            TargetId = _tenant.TenantId,
            RequireExactReferences = true,
        };
        var resolved = (await source.ResolveAsync(draft, Ct)).Value;
        Assert.Equal(9u, resolved.BaseVersion);
        var save = (await ((IAssistantActionSaveSource)source).ValidateAsync(resolved, 7, Ct)).Value;
        var request = Assert.IsType<UpdateOrganizationBrandRequest>(save.Request);
        Assert.Equal(new UpdateOrganizationBrandRequest(Colors with { Primary = "#FFD400" }, "poppins", 7), request);
    }

    [Fact]
    public async Task Chat_resolves_font_names_and_automatic_without_resetting_other_fields()
    {
        var source = Source;
        var draft = new AssistantActionDraft(source.Definitions.Single(), "Marca", [Field("font", "Public Sans"), Field("menu", "auto")]);
        var resolved = (await source.ResolveAsync(draft, Ct)).Value;
        var review = (await source.ReviewAsync(resolved, Ct)).Value;
        Assert.Equal("public-sans", review.Values.Single(v => v.Field == "font").Value.GetString());
        Assert.Equal("auto", review.Values.Single(v => v.Field == "menu").Value.GetString());
        var save = (await ((IAssistantActionSaveSource)source).ValidateAsync(resolved, null, Ct)).Value;
        Assert.Equal(new UpdateOrganizationBrandRequest(Colors with { Menu = null }, "public-sans", 9), save.Request);
        _tenant.TenantId = Guid.CreateVersion7();
        Assert.True((await source.ReviewAsync(resolved, Ct)).IsFailure);
        Assert.True((await ((IAssistantActionSaveSource)source).ValidateAsync(resolved, 9, Ct)).IsFailure);
    }

    [Fact]
    public async Task Other_organization_company_or_personal_context_does_not_read_any_brand()
    {
        var source = Source;
        var draft = new AssistantActionDraft(source.Definitions.Single(), null, [Field("font", "inter")])
        {
            TargetId = Guid.CreateVersion7(),
            RequireExactReferences = true,
        };
        Assert.True((await source.ResolveAsync(draft, Ct)).IsFailure);
        Assert.True((await source.ResolveAsync(draft with { TargetId = _tenant.TenantId, CompanyId = Guid.CreateVersion7() }, Ct)).IsFailure);
        _tenant.TenantKind = null;
        Assert.True((await source.ResolveAsync(draft with { TargetId = _tenant.TenantId }, Ct)).IsFailure);
        Assert.Equal(0, _reader.Reads);
    }

    [Fact]
    public async Task Invalid_empty_duplicate_and_unavailable_choices_are_rejected()
    {
        var source = Source;
        var draft = new AssistantActionDraft(source.Definitions.Single(), "Brand", []);
        Assert.True((await source.ResolveAsync(draft, Ct)).IsFailure);
        foreach (var field in new[] { Field("font", "Comic Sans"), Field("primary", "blue"), Field("logo", "auto") })
            Assert.True((await source.ResolveAsync(draft with { Values = [field] }, Ct)).IsFailure);
        var menu = Field("menu", "#114488");
        Assert.True((await source.ResolveAsync(draft with { Values = [menu, menu] }, Ct)).IsFailure);
        var choices = (await source.ListChoicesAsync(new(draft.Action, "font", "Poppins", 1, null), Ct)).Value;
        Assert.Equal("poppins", Assert.Single(choices.Items).Id);
    }

    private static AssistantActionInput Field(string name, string value) => new(name, JsonSerializer.SerializeToElement(value));

    private sealed class Reader : IOrganizationBrandReader
    {
        internal int Reads { get; private set; }

        public Task<OrganizationBrandSummaryRow?> FindCurrentAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<OrganizationBrandRow?> FindDetailAsync(CancellationToken cancellationToken)
        {
            Reads++;
            return Task.FromResult<OrganizationBrandRow?>(new(9, Colors, "poppins", []));
        }

        public Task<IReadOnlyList<OrganizationBrandImageRow>> ListImagesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<LegacyLogoRow?> FindLegacyLogoAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
