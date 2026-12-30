using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Validation;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormSettingsActionSourceTests
{
    [Theory]
    [InlineData(1, "maxFileMiB", 12, false)]
    [InlineData(2, "maxFileMiB", 12, false)]
    [InlineData(2, "loadsPerSpreadsheet", 4, true)]
    [InlineData(2, "rereadsPerPersonPerDay", 6, true)]
    [InlineData(2, "pdfPages", 6, true)]
    [InlineData(2, "pdfPages", 4, false)]
    [InlineData(2, "proposedExpiryDays", 29, true)]
    [InlineData(2, "discardedRetentionDays", 29, true)]
    [InlineData(2, "discardedRetentionDays", 31, false)]
    public async Task Confirmation_uses_the_current_limits_and_the_declared_version(int version, string field, int value, bool screen)
    {
        var reader = new SettingsReader { Current = new(8, 7) { DocumentLimits = new(3, 5, 5, 3, 30, 30) } };
        var source = Source(reader, Guid.NewGuid());
        var inputs = new List<AssistantActionInput> { new("maxFileMiB", JsonSerializer.SerializeToElement(12)) };
        if (field != "maxFileMiB") inputs.Add(new(field, JsonSerializer.SerializeToElement(value)));
        var action = source.Definitions.Single(item => item.Version == version);
        var ct = TestContext.Current.CancellationToken;
        var proposal = (await source.ResolveAsync(new(action, FormSettingsActionSource.TargetLabel, inputs), ct)).Value;
        var review = (await source.ReviewAsync(proposal, ct)).Value;

        Assert.Equal(screen, proposal.NeedsScreen);
        Assert.Equal(screen, review.NeedsScreen);
        Assert.Equal("8", review.Values[0].Before);
        Assert.Equal(8, proposal.PreviousNumbers!["maxFileMiB"]);
        if (field == "pdfPages" && !screen)
        {
            reader.Current = new(8, 8) { DocumentLimits = new(3, 2, 5, 3, 30, 30) };
            Assert.True((await source.ReviewAsync(proposal, ct)).Value.NeedsScreen);
        }
    }

    [Fact]
    public async Task Exact_mcp_target_must_match_the_active_organization()
    {
        var organizationId = Guid.CreateVersion7();
        var reader = new SettingsReader();
        var source = Source(reader, organizationId);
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
        var review = (await source.ReviewAsync(resolved.Value, ct)).Value;
        Assert.Equal("17", Assert.Single(review.Values).Before);
        var save = await ((IAssistantActionSaveSource)source)
            .ValidateAsync(resolved.Value, 0, ct);
        Assert.True(save.IsSuccess);
        Assert.Equal(new UpdateFormSettingsRequest(12, 0), Assert.IsType<UpdateFormSettingsRequest>(save.Value.Request));
    }

    [Fact]
    public async Task V2_resolves_document_limits_without_changing_the_fields_of_a_v1_proposal()
    {
        var organization = Guid.CreateVersion7();
        var source = Source(new SettingsReader(), organization);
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

    private static FormSettingsActionSource Source(SettingsReader reader, Guid organization)
    {
        var tenant = new FakeTenantContext { TenantId = organization, TenantKind = TenantKind.Business };
        var settings = new FormSettingsResolver(reader, new([new FormsModuleLimitContributor(reader)]), tenant);
        return new FormSettingsActionSource(new FormSettingsActionReader(reader, settings), tenant, [new UpdateFormSettingsRequestValidator()]);
    }

    private sealed class SettingsReader : IFormSettingsReader
    {
        internal int OrganizationReads { get; private set; }
        internal FormOrganizationSettingsRow? Current { get; set; }

        public Task<FormPlatformSettingsRow?> FindPlatformAsync(CancellationToken ct) =>
            Task.FromResult<FormPlatformSettingsRow?>(new(17, 1));

        public Task<FormOrganizationSettingsRow?> FindOrganizationAsync(CancellationToken ct)
        {
            OrganizationReads++;
            return Task.FromResult(Current);
        }
    }
}
