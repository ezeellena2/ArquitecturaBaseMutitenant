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
        var draft = new AssistantActionDraft(Assert.Single(source.Definitions), null,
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
