using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>S1. La bandeja no depende del proveedor. Un turno viejo tampoco puede retirar una señal nueva.</summary>
public sealed class HelpdeskSyncServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateTime Start = new(2026, 12, 28, 15, 32, 0, DateTimeKind.Utc);
    private readonly FakeTenantContext tenant = new() { TenantId = Guid.CreateVersion7() };
    private readonly HelpdeskRequest request = HelpdeskRequest.CreateForIntegration(Guid.CreateVersion7(),
        HelpdeskRequestType.Problem, "Pedido", "Detalle", Start).Value;
    private readonly List<string> calls = [];
    private readonly FakeUnitOfWork transaction = new();
    private bool enabled = true;
    private SyncHelpdeskRequests Turn => new(tenant.RequiredTenantId, Guid.CreateVersion7());

    [Fact]
    public async Task Publishing_alone_does_not_fabricate_a_delivery_or_republish_the_same_claim()
    {
        var service = Create();
        var item = await ClaimAsync(service);
        Assert.Equal(OrganizationTurnItemOutcome.Done, await service.ProcessAsync(Turn, item, Ct));
        Assert.Null(request.NextAttemptAtUtc);
        Assert.Equal(HelpdeskDeliveryState.Pending, request.DeliveryState);
        Assert.Null(request.JiraId);
        Assert.Equal(0, request.Attempts);
        Assert.Equal(1, request.Revision);
        await service.ProcessAsync(Turn, item, Ct);
        Assert.Equal(["inbox"], calls);
    }

    [Fact]
    public async Task An_unavailable_step_after_publication_waits_without_charging_a_rejection()
    {
        var service = Create(Step(() => HelpdeskRequestErrors.NotFound));
        var item = await ClaimAsync(service);
        Assert.Equal(OrganizationTurnItemOutcome.RetryLater, await service.ProcessAsync(Turn, item, Ct));
        Assert.Equal(["inbox", "step"], calls);
        await service.RecordRetryAsync(Turn, item, Start.AddMinutes(1), Ct);
        Assert.Equal(Start.AddMinutes(1), request.NextAttemptAtUtc);
        Assert.Equal(0, request.Attempts);
        Assert.Equal(Start, request.LastChangedAtUtc);
        await service.RecordRetryAsync(Turn, item, null, Ct);
        Assert.Equal(Start.AddMinutes(1), request.NextAttemptAtUtc);
    }

    [Fact]
    public async Task Link_during_delivery_requests_a_second_projection_and_reread()
    {
        var service = Create(Step(() =>
        {
            Assert.True(request.LinkTicket("1", "SOP-1", Start.AddSeconds(3)));
            return Result.Success();
        }));
        var item = await ClaimAsync(service);
        await service.ProcessAsync(Turn, item, Ct);
        Assert.Equal(Start.AddSeconds(3), request.NextAttemptAtUtc);
        Assert.Equal(Start.AddSeconds(3), request.RefreshPendingSinceUtc);
        Assert.Equal(2, request.Revision);
        Assert.Equal(["inbox", "step"], calls);
    }

    [Fact]
    public async Task Foreign_or_disabled_turn_neither_publishes_nor_removes_pending_work()
    {
        var service = Create();
        var item = await ClaimAsync(service);
        await service.ProcessAsync(new SyncHelpdeskRequests(Guid.CreateVersion7()), item, Ct);
        enabled = false;
        await service.ProcessAsync(Turn, item, Ct);
        Assert.Empty(calls);
        Assert.Equal(item.VersionAtUtc, request.NextAttemptAtUtc);
        Assert.Null(await service.ClaimNextDueAsync(Start.AddMinutes(10), Start.AddMinutes(11), Ct));
    }

    [Fact]
    public async Task Disabled_during_the_last_step_keeps_the_pending_request_for_reactivation()
    {
        var service = Create(Step(() =>
        {
            enabled = false;
            return Result.Success();
        }));
        var item = await ClaimAsync(service);
        await service.ProcessAsync(Turn, item, Ct);
        Assert.Equal(item.VersionAtUtc, request.NextAttemptAtUtc);
        enabled = true;
        Assert.NotNull(await service.ClaimNextDueAsync(Start.AddMinutes(6), Start.AddMinutes(11), Ct));
    }

    [Fact]
    public async Task Activation_wakes_only_the_current_organization_and_module()
    {
        var writer = InterfaceStub.Of<IHelpdeskTurnWriter>(new()
        {
            [nameof(IHelpdeskTurnWriter.SendAsync)] = _ => { calls.Add("turn"); return Task.CompletedTask; },
        });
        var observer = new HelpdeskActivationObserver(tenant, writer);
        await observer.OnModuleActivatedAsync(tenant.RequiredTenantId, "other", Ct);
        Assert.Empty(calls);
        await observer.OnModuleActivatedAsync(tenant.RequiredTenantId, HelpdeskFeature.Key, Ct);
        Assert.Equal(["turn"], calls);
    }

    private async Task<OrganizationTurnItem> ClaimAsync(HelpdeskSyncService service)
    {
        Assert.Equal(Start, request.NextAttemptAtUtc);
        var item = await service.ClaimNextDueAsync(Start, Start.AddMinutes(5), Ct);
        Assert.NotNull(item);
        Assert.Equal(Start.AddMinutes(5), item.VersionAtUtc);
        return item;
    }

    private IHelpdeskSyncStep Step(Func<Result> process) => InterfaceStub.Of<IHelpdeskSyncStep>(new()
    {
        [nameof(IHelpdeskSyncStep.ExecuteAsync)] = _ =>
        {
            calls.Add("step");
            return Task.FromResult(process());
        },
    });

    private HelpdeskSyncService Create(params IHelpdeskSyncStep[] steps)
    {
        var requests = InterfaceStub.Of<IHelpdeskSyncRepository>(new()
        {
            [nameof(IHelpdeskSyncRepository.ClaimNextDueAsync)] = args =>
            {
                request.ClaimSync((DateTime)args[1]!);
                return Task.FromResult<OrganizationTurnItem?>(new OrganizationTurnItem(request.Id, request.Attempts)
                { VersionAtUtc = request.NextAttemptAtUtc });
            },
            [nameof(IHelpdeskSyncRepository.OwnsClaimAsync)] = args =>
                Task.FromResult(request.NextAttemptAtUtc == (DateTime)args[1]!),
            [nameof(IHelpdeskSyncRepository.LockAsync)] = _ => Task.FromResult<HelpdeskRequest?>(request),
        });
        var tenants = InterfaceStub.Of<ITenantReader>(new()
        {
            [nameof(ITenantReader.FindByIdAsync)] = _ =>
                Task.FromResult<TenantRow?>(new(tenant.RequiredTenantId, TenantKind.Business, TenantStatus.Active, "Sur")),
        });
        var features = InterfaceStub.Of<IPlatformTenantFeatureAvailability>(new()
        {
            [nameof(IPlatformTenantFeatureAvailability.IsBusinessModuleEnabledAsync)] = _ => Task.FromResult(enabled),
        });
        var inbox = InterfaceStub.Of<IHelpdeskInboxService>(new()
        {
            [nameof(IHelpdeskInboxService.PublishAsync)] = _ => { calls.Add("inbox"); return Task.FromResult(Result.Success()); },
        });
        var guard = new HelpdeskSyncGuard(tenant, tenants, features, new(true, false));
        return new HelpdeskSyncService(requests, inbox, steps, guard, new OrganizationTurnIssuer(
            InterfaceStub.Of<IOrganizationTurnQueue>([])), transaction, TimeProvider.System,
            NullLogger<HelpdeskSyncService>.Instance);
    }
}
