using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormSettingsActionSourceTests
{
    [Fact]
    public async Task Exact_mcp_target_must_match_the_active_organization()
    {
        var organizationId = Guid.CreateVersion7();
        var reader = new SettingsReader();
        var source = new FormSettingsActionSource(reader,
            new FakeTenantContext { TenantId = organizationId, TenantKind = TenantKind.Business }, [new UpdateFormSettingsRequestValidator()]);
        var draft = new AssistantActionDraft(source.Definitions.Single(action => action.Key == FormSettingsActionSource.ActionKey), null,
            [new(FormSettingsActionSource.MaxFileMiBField, JsonSerializer.SerializeToElement(12))])
        {
            RequireExactReferences = true,
            TargetId = Guid.CreateVersion7(),
        };
        var ct = TestContext.Current.CancellationToken;

        var denied = await source.ResolveAsync(draft, ct);

        Assert.True(denied.IsFailure);
        Assert.Equal(TenantErrors.NotFoundCode, denied.Error.Code);
        Assert.Equal(0, reader.OrganizationReads);

        var resolved = await source.ResolveAsync(draft with { TargetId = organizationId }, ct);

        Assert.True(resolved.IsSuccess);
        var save = await ((IAssistantActionSaveSource)source)
            .ValidateAsync(resolved.Value, 0, ct);
        Assert.True(save.IsSuccess);
        Assert.Equal(new UpdateFormSettingsRequest(12, 0), Assert.IsType<UpdateFormSettingsRequest>(save.Value.Request));
    }

    [Fact]
    public async Task V2_resolves_document_limits_without_changing_the_fields_of_a_v1_proposal()
    {
        var organization = Guid.CreateVersion7();
        var source = new FormSettingsActionSource(new SettingsReader(),
            new FakeTenantContext { TenantId = organization, TenantKind = TenantKind.Business }, [new UpdateFormSettingsRequestValidator()]);
        var fields = new AssistantActionInput[]
        {
            new(FormSettingsActionSource.MaxFileMiBField, JsonSerializer.SerializeToElement(12)),
            new("pdfPages", JsonSerializer.SerializeToElement(5)),
        };
        var old = source.Definitions.Single(action => action.Key == FormSettingsActionSource.ActionKey);
        var newer = source.Definitions.Single(action => action.Key == FormSettingsActionSource.DocumentSettingsActionKey);
        var draft = new AssistantActionDraft(newer, null, fields) { RequireExactReferences = true, TargetId = organization };
        var ct = TestContext.Current.CancellationToken;

        Assert.True((await source.ResolveAsync(draft with { Action = old }, ct)).IsFailure);
        var resolved = await source.ResolveAsync(draft, ct);
        Assert.True(resolved.IsSuccess);
        var validated = await ((IAssistantActionSaveSource)source).ValidateAsync(resolved.Value, 0, ct);
        Assert.True(validated.IsSuccess);
        var request = Assert.IsType<UpdateFormSettingsRequest>(validated.Value.Request);
        Assert.Equal(new UpdateFormSettingsRequest(12, 0) { PdfPages = 5 }, request);

        var invalid = draft with { Values = [fields[0], new("pdfPages", JsonSerializer.SerializeToElement(11))] };
        Assert.True((await source.ResolveAsync(invalid, ct)).IsFailure);
    }

    private sealed class SettingsReader : IFormSettingsReader
    {
        internal int OrganizationReads { get; private set; }

        public Task<FormPlatformSettingsRow?> FindPlatformAsync(CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<FormOrganizationSettingsRow?> FindOrganizationAsync(CancellationToken ct)
        {
            OrganizationReads++;
            return Task.FromResult<FormOrganizationSettingsRow?>(null);
        }
    }
}
