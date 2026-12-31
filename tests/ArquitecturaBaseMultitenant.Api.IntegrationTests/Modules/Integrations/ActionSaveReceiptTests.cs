using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.AssistantActions;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;
using ArquitecturaBaseMultitenant.Api.Modules.Forms;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>Dos servidores comparten el comprobante de la persona, sin repetir la escritura.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class ActionSaveReceiptTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public Task A_second_host_recovers_the_invitation_without_a_second_audit_entry() =>
        VerifyAsync("users.invite@1");

    [Theory]
    [InlineData("forms.settings.edit@1")]
    [InlineData("forms.settings.edit@2")]
    [InlineData("catalogoptions.edit@1")]
    [InlineData("formfolders.create@1")]
    [InlineData("formfolders.edit@1")]
    [InlineData("formfolders.move@1")]
    [InlineData("formfolders.forms.assign@1")]
    [InlineData("forms.folders.assign@1")]
    [InlineData("formcatalogs.folders.assign@1")]
    public Task Forms_buttons_recover_their_receipt_before_checking_the_old_version(string action) =>
        VerifyAsync(action);

    private async Task VerifyAsync(string action)
    {
        var invite = action == "users.invite@1";
        IAssistantActionScenarioSource scenarios = action switch
        {
            "users.invite@1" => new OrganizationUserActionScenarios(),
            "forms.settings.edit@1" or "forms.settings.edit@2" => new FormSettingsActionScenarios(),
            "catalogoptions.edit@1" => new FormCatalogActionScenarios(),
            _ => new FormFolderActionScenarios(),
        };
        var data = await scenarios.PrepareAsync(factory, action, Ct);
        using var client = data.Client;
        await using var second = factory.WithWebHostBuilder(_ => { });
        var request = new IdempotentRequest(Guid.NewGuid(), new string('a', 64), "test:" + action);
        var caller = new McpActionInvokerTests.Caller { Channel = CapabilityChannel.WhatsApp };
        var writes = 0;

        uint? version = null;
        if (invite)
        {
            // El rol de Configuración exige la pantalla. La invitación permitida solo otorga lectura de empresas.
            var restricted = await ExecuteAsync(factory.Services, request with { Key = Guid.NewGuid() }, restrictedRole: true);
            Assert.Equal(CapabilityErrors.NotAvailable, restricted.Error);
            Assert.Equal(0, writes);
        }
        var first = await ExecuteAsync(factory.Services, request);
        Assert.True(first.IsSuccess, first.Error.Code);
        var saved = await ReceiptAsync(second.Services, data.TenantId, request.Key);
        Assert.NotNull(saved);
        Assert.Equal(data.Requester.UserId, saved.OwnerUserId);
        Assert.Equal(data.TenantId, saved.TenantId);
        Assert.Null(await ReceiptAsync(second.Services, data.OtherTenantId, request.Key));

        var auditId = invite ? await InvitationAuditAsync(second.Services, saved) : (Guid?)null;
        caller.Allowed = false;
        Assert.Equal(CapabilityErrors.NotAvailable, (await ExecuteAsync(second.Services, request)).Error);
        caller.Allowed = true;
        var repeated = await ExecuteAsync(second.Services, request);
        Assert.True(repeated.IsSuccess, repeated.Error.Code);
        Assert.Equal(JsonSerializer.Serialize(first.Value), JsonSerializer.Serialize(repeated.Value));
        Assert.Equal(RequestErrors.IdempotencyKeyReused,
            (await ExecuteAsync(second.Services, request with { BodyHash = new string('b', 64) })).Error);
        Assert.Equal(1, writes);
        if (invite) Assert.Equal(auditId, await InvitationAuditAsync(factory.Services, saved));

        async Task<Result<object>> ExecuteAsync(IServiceProvider host, IdempotentRequest operation, bool restrictedRole = false)
        {
            await using var parent = host.CreateAsyncScope();
            var services = parent.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(data.TenantId);
            return await services.GetRequiredService<ILinkedAccountScope>().RunForLinkedAccountAsync<IServiceProvider, object>(
                data.Requester.UserId, async (inner, token) =>
                {
                    var source = inner.GetServices<IAssistantActionSource>().OfType<IAssistantActionSaveSource>()
                        .Single(candidate => candidate.Definitions.Any(definition => definition.Key == action));
                    var definition = source.Definitions.Single(item => item.Key == action);
                    var inputs = restrictedRole ? data.Valid.Values.Where(v => v.Field is "email" or "roles").ToArray()
                        : invite ? data.Hidden.Values
                        : action == "catalogoptions.edit@1"
                            ? RoleActionScenarios.Case(data.Valid.Target, ("options", new[] { new { op = "change", key = "ROJ", row = new { text = "Rubí" } } })).Values
                            : data.Valid.Values;
                    var draft = new AssistantActionDraft(definition, data.Valid.Target, inputs);
                    var binding = inner.GetRequiredService<IdempotentRequestContext>();
                    var invoker = ActivatorUtilities.CreateInstance<ActionSaveInvoker>(inner);
                    if (writes == 0 && definition.Kind == AssistantActionKind.Edit)
                    {
                        var proposal = await source.ResolveAsync(draft, token);
                        Assert.True(proposal.IsSuccess, proposal.Error.Code);
                        Assert.False(proposal.Value.NeedsScreen);
                        version = proposal.Value.BaseVersion;
                        Assert.NotNull(version);
                    }
                    IAssistantActionWriter writer = scenarios switch
                    {
                        OrganizationUserActionScenarios => new OrganizationUserActionWriter(inner.GetRequiredService<IOrganizationUserService>()),
                        FormSettingsActionScenarios => new FormSettingsActionWriter(inner.GetRequiredService<IFormSettingsService>(),
                            inner.GetRequiredService<ITenantContext>()),
                        FormCatalogActionScenarios => new FormCatalogActionWriter(inner.GetRequiredService<IFormCatalogService>()),
                        FormFolderActionScenarios => new FormFolderActionWriter(inner.GetRequiredService<IFormFolderService>(),
                            inner.GetRequiredService<IFormFolderAssignmentService>()),
                        _ => throw new InvalidOperationException(action),
                    };
                    var destination = new ActionSaveInvoker.Destination(writer.SaveRoutes, (prepared, ct) =>
                    {
                        writes++;
                        return writer.WriteAsync(prepared, ct);
                    });
                    var result = await invoker.InvokeAsync(source, destination, draft, version, caller, operation, token);
                    Assert.Null(binding.ActionCaller);
                    Assert.Null(binding.ActionOwner);
                    Assert.Null(binding.Request);
                    Assert.Null(binding.CommittedBinding);
                    return result;
                }, Ct);
        }
    }

    private static async Task<Guid> InvitationAuditAsync(IServiceProvider host, DurableIdempotencyBinding receipt)
    {
        await using var scope = host.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(receipt.TenantId);
        var entry = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AuditEntry>()
            .AsNoTracking().SingleAsync(row => row.EntityType == nameof(Invitation) && row.EntityId == receipt.TargetId, Ct);
        Assert.Equal(AuditAction.Created, entry.Action);
        Assert.Equal(AuditActorKind.User, entry.ActorKind);
        Assert.Equal(receipt.OwnerUserId, entry.ActorId);
        return entry.Id;
    }

    private static async Task<DurableIdempotencyBinding?> ReceiptAsync(IServiceProvider host, Guid tenantId, Guid key)
    {
        await using var scope = host.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<DurableIdempotencyBinding>()
            .AsNoTracking().SingleOrDefaultAsync(row => row.Key == key, Ct);
    }
}
