using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationSettings;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Features;

/// <summary>Las fechas civiles y el motivo público llegan al modelo sin ids, versiones ni derechos de escritura por MCP.</summary>
public sealed class ModuleChannelsTests
{
    [Fact]
    public async Task An_organization_read_keeps_the_history_but_never_the_request_id_or_concurrency_version()
    {
        var service = new Organization();
        var source = new OrganizationModuleReadSource(service, service);
        Assert.Equal([1, 2], source.Capabilities.Where(item => item.Key == "org_modules").Select(item => item.Version));
        var capability = source.Capabilities[^1];
        Assert.Contains(Permissions.Modules.Read, capability.Permissions);
        Assert.True(capability.Exposure.Allows(CapabilityChannel.Mcp, Access.Business));
        var read = await source.ExecuteAsync(capability, new(JsonSerializer.SerializeToElement(new { module = "example" })),
            TestContext.Current.CancellationToken);
        Assert.True(read.IsSuccess);
        Assert.Equal("example", service.Key);
        var data = JsonSerializer.Serialize(read.Value.AssistantProjection!.Data);
        Assert.Contains("America/Argentina/Buenos_Aires", data);
        Assert.Contains("2027-03-31", data);
        Assert.Contains("Motivo visible", data);
        Assert.True(JsonSerializer.SerializeToElement(read.Value.AssistantProjection.Data).GetProperty("Items")[0]
            .GetProperty("CanUseNow").GetBoolean());
        Assert.DoesNotContain(service.RequestId.ToString(), data);
        Assert.DoesNotContain("777999", data);
        Assert.Empty(read.Value.AssistantProjection.Subjects);
    }

    [Fact]
    public void A_creation_counts_only_the_path_of_the_declared_resolved_choice()
    {
        var action = Assert.Single(new ModuleActionSource(null!).Definitions, item => item.Kind == AssistantActionKind.Create);
        static AssistantActionResolvedValue Choice(string key) =>
            new("module", JsonSerializer.SerializeToElement("other"), JsonSerializer.SerializeToElement(key), null);
        const string saved = "/api/organization/modules/example/requests";
        Assert.True(AssistantProposalBuilder.SavedBy(action, saved, [Choice("example")]));
        Assert.False(AssistantProposalBuilder.SavedBy(action, saved, [Choice("other")]));
        const string receipt = "/api/organization/modules?key=example";
        Assert.True(AssistantProposalBuilder.SavedBy(action, saved, [Choice("other")], receipt));
        Assert.True(AssistantProposalBuilder.SavedBy(action, saved, [Choice("other")], "https://localhost" + receipt));
        Assert.False(AssistantProposalBuilder.SavedBy(action, saved, [Choice("other")], "/api/organization/modules?key=other"));
        Assert.False(AssistantProposalBuilder.SavedBy(action, saved, [Choice("example")], "/api/organization/modules?key=other"));
        Assert.False(AssistantProposalBuilder.SavedBy(action, saved, [Choice("other")], receipt + "&key=other"));
        Assert.False(AssistantProposalBuilder.SavedBy(action, saved, [Choice("other")], "/api/roles?key=example"));
        Assert.False(AssistantProposalBuilder.SavedBy(action, saved, [], receipt));
        Assert.False(AssistantProposalBuilder.SavedBy(action, "/api/organization/modules/a%2Fb/requests",
            [Choice("other")], "/api/organization/modules?key=a%2Fb"));
        Assert.False(AssistantProposalBuilder.SavedBy(action, "/api/organization/modules/%65xample/requests", [Choice("example")]));
        Assert.False(AssistantProposalBuilder.SavedBy(action, "/api/organization/modules/a%2Fb/requests", [Choice("a%2Fb")]));
        Assert.False(AssistantProposalBuilder.SavedBy(action, saved, []));
        Assert.False(AssistantProposalBuilder.SavedBy(action with { Fields = [] }, saved, [Choice("example")]));
        Assert.False(AssistantProposalBuilder.SavedBy(action with { Fields = [] }, "/api/organization/modules/{key}/requests", []));
        var fixedRoute = action with { SaveRoute = "POST api/items", Fields = [] };
        Assert.True(AssistantProposalBuilder.SavedBy(fixedRoute, "/api/items", []));
        Assert.False(AssistantProposalBuilder.SavedBy(fixedRoute, "/api/items/other", []));
    }

    [Fact]
    public void Only_the_non_personal_platform_catalog_can_leave_the_web_and_no_module_change_can_leave_it_through_mcp()
    {
        var reads = new PlatformModuleReadSource(null!, null!, null!, null!, null!).Capabilities;
        var catalog = Assert.Single(reads, capability => capability.Key == "platform_modules");
        Assert.Equal(CapabilityExposure.PlatformWithoutPeople, catalog.Exposure);
        // Los precios no nombran a quien los publicó. Los topes de una organización quedan en la web.
        var prices = Assert.Single(reads, capability => capability.Key == "platform_module_prices");
        Assert.Equal(CapabilityExposure.PlatformWithoutPeople, prices.Exposure);
        Assert.Equal(5, reads.Count);
        Assert.All(reads.Except([catalog, prices]), capability => Assert.Equal(CapabilityExposure.Platform, capability.Exposure));
        var actions = new ModuleActionSource(null!).Definitions;
        Assert.Equal(2, actions.Count);
        Assert.All(actions, action => Assert.False(action.Exposure.Allows(CapabilityChannel.Mcp, Access.Business)));
    }

    [Fact]
    public async Task The_catalog_never_names_operators_and_the_queue_associates_each_visible_person_with_the_account()
    {
        var ct = TestContext.Current.CancellationToken;
        var service = new Platform();
        var source = new PlatformModuleReadSource(service, service, null!, null!, null!);
        var catalog = await source.ExecuteAsync(source.Capabilities.Single(item => item.Key == "platform_modules"),
            new(JsonSerializer.SerializeToElement(new { })), ct);
        var visible = JsonSerializer.Serialize(catalog.Value.AssistantProjection!.Data);
        Assert.DoesNotContain("motivo-interno", visible);
        Assert.DoesNotContain("Operador", visible);
        Assert.DoesNotContain(service.OperatorId.ToString(), visible);
        Assert.Empty(catalog.Value.AssistantProjection.Subjects);
        var queue = await source.ExecuteAsync(source.Capabilities.Single(item => item.Key == "platform_module_requests"),
            new(JsonSerializer.SerializeToElement(new { module = "orders", status = "Pending", organization = "Delta", page = 2 })), ct);
        Assert.Equal(("orders", ModuleRequestState.Pending, "Delta", 2, 20),
            (service.Filter!.Key!, service.Filter.Status!.Value, service.Filter.Search!, service.Filter.Page, service.Filter.PageSize));
        var projected = JsonSerializer.Serialize(queue.Value.AssistantProjection!.Data);
        Assert.DoesNotContain("motivo-interno", projected);
        Assert.Contains("motivo-publico", projected);
        Assert.DoesNotContain("Operador", projected);
        Assert.Contains("Carla", projected);
        Assert.Equal(service.PersonId, Assert.Single(queue.Value.AssistantProjection.SubjectUserIds));
    }

    private sealed class Platform : IPlatformModuleService, IPlatformModuleRequestService
    {
        public Guid OperatorId { get; } = Guid.NewGuid();
        public Guid PersonId { get; } = Guid.NewGuid();
        public ListModuleRequestsRequest? Filter { get; private set; }
        private static readonly DateTime ChangedAtUtc = new(2026, 12, 25, 13, 0, 0, DateTimeKind.Utc);

        public Task<Result<IReadOnlyList<PlatformModuleResponse>>> ListAsync(CancellationToken ct) =>
            Task.FromResult(Result.Success<IReadOnlyList<PlatformModuleResponse>>(
                [new("orders", "Pedidos", "Vender", true, 4, 2, 7, new(ChangedAtUtc, new(OperatorId, "Operador"), "motivo-interno"))]));

        public Task<Result<PagedResult<PlatformModuleRequestResponse>>> ListRequestsAsync(ListModuleRequestsRequest request, CancellationToken ct)
        {
            Filter = request;
            var row = new PlatformModuleRequestResponse(Guid.NewGuid(), Guid.NewGuid(), "Delta", "delta", TenantStatus.Active,
                "orders", "Pedidos", true, ModuleRequestState.Pending, new(PersonId, "Carla"), ChangedAtUtc,
                null, null, null, null, null, false, null,
                new(ModuleRequestState.Rejected, ChangedAtUtc.AddDays(-5), "motivo-interno", "motivo-publico", null), 17, []);
            return Task.FromResult(Result.Success(new PagedResult<PlatformModuleRequestResponse>([row], 2, 20, 21)));
        }

        public Task<Result<VersionResponse>> UpdateAsync(string key, UpdateModuleOfferRequest request, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<Result<ModuleRequestFilterCounts>> CountRequestsAsync(ListModuleRequestsRequest request, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<Result<VersionResponse>> ApproveAsync(Guid id, ApproveModuleRequest request, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<Result<VersionResponse>> RejectAsync(Guid id, RejectModuleRequest request, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class Organization : IOrganizationModuleService, ITenantSettingsReader
    {
        public string? Key { get; private set; }
        public Guid RequestId { get; } = Guid.NewGuid();
        public Task<Result<IReadOnlyList<OrganizationModuleResponse>>> ListAsync(string? key, CancellationToken ct)
        {
            Key = key;
            var request = new OrganizationModuleRequestResponse(RequestId, ModuleRequestState.Rejected,
                new DateTime(2026, 12, 25, 13, 0, 0, DateTimeKind.Utc), null, "Motivo visible", 777999u);
            return Task.FromResult(Result.Success<IReadOnlyList<OrganizationModuleResponse>>(
                [new("example", "Ejemplo", "Consulta", "Se pausa", true, OrganizationModuleState.On,
                    true, new DateOnly(2027, 3, 31), null, null, [], request, [])]));
        }

        public Task<TenantSettingsRow?> FindCurrentAsync(CancellationToken cancellationToken) =>
            Task.FromResult<TenantSettingsRow?>(new(Guid.NewGuid(), "es-AR", "America/Argentina/Buenos_Aires", "ARS"));

        public Task<Result<ModuleRequestedResponse>> RequestAsync(string key, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result<ModuleTrialResponse>> StartTrialAsync(string key, StartModuleTrialRequest request, CancellationToken ct) => throw new NotSupportedException();
        public Task<Result> CancelAsync(Guid id, uint? version, CancellationToken ct) => throw new NotSupportedException();
    }
}
