using System.Collections.Concurrent;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Idempotency;

[ApiController]
[Route("test/durable-idempotency")]
public sealed class DurableIdempotencyTestController(
    IUnitOfWork unitOfWork,
    IDurableIdempotencyWriter durableWriter,
    IPermissionService permissions,
    ITenantContext tenantContext,
    ICurrentUser currentUser) : ControllerBase
{
    public const string CreatedKind = "test:durable-created";
    public const string OkKind = "test:durable-ok";
    public const string AcceptedKind = "test:durable-accepted";
    public const string PlatformKind = "test:durable-platform";

    [HttpPost("business/created")]
    [HttpPost("business/created-alternate")]
    [Access(Access.Business)]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [IdempotencyDurable]
    public async Task<IActionResult> CreateBusiness(
        [FromBody] DurableProbeHttpRequest request,
        CancellationToken cancellationToken)
    {
        var gate = DurableProbeRegistry.GetOrAddGate(request.GateId);
        gate.Started.TrySetResult();
        await gate.Release.Task.WaitAsync(cancellationToken);

        var result = await unitOfWork.ExecuteInTransactionAsync<Result<DurableProbeResponse>>(
            async ct =>
            {
                var actorUserId = currentUser.UserId ?? Guid.Empty;
                if (actorUserId == Guid.Empty || !await permissions.HasPermissionAsync(actorUserId, Permissions.Roles.Read, ct))
                {
                    return Error.Forbidden("General.Forbidden", "Forbidden.");
                }

                var item = DurableProbeRegistry.Create(
                    tenantContext.RequiredTenantId,
                    actorUserId,
                    request.Name);
                durableWriter.Bind(CreatedKind, item.Id);

                if (request.Rollback)
                {
                    DurableProbeRegistry.Remove(item.Id);
                    return Error.Validation("Test.Durable.Rollback", "Simulated rollback.");
                }

                return new DurableProbeResponse(item.Id, item.Name, gate.NextExecution());
            },
            CommitPolicy.OnSuccess,
            cancellationToken);

        return result.ToCreatedResult(this, value => $"/test/durable-idempotency/items/{value.Id:D}");
    }

    [HttpPost("business/ok")]
    [Access(Access.Business)]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [IdempotencyDurable]
    public async Task<IActionResult> OkBusiness(
        [FromBody] DurableProbeHttpRequest request,
        CancellationToken cancellationToken)
    {
        var gate = DurableProbeRegistry.GetOrAddGate(request.GateId);
        var result = await unitOfWork.ExecuteInTransactionAsync<Result<DurableProbeResponse>>(
            ct =>
            {
                var item = DurableProbeRegistry.Create(
                    tenantContext.RequiredTenantId,
                    currentUser.UserId ?? Guid.Empty,
                    request.Name);
                durableWriter.Bind(OkKind, item.Id);
                return Task.FromResult(Result.Success(new DurableProbeResponse(item.Id, item.Name, gate.NextExecution())));
            },
            CommitPolicy.OnSuccess,
            cancellationToken);

        return result.ToActionResult(this);
    }

    [HttpPost("business/accepted")]
    [Access(Access.Business)]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [IdempotencyDurable]
    public async Task<IActionResult> AcceptedBusiness(
        [FromBody] DurableProbeHttpRequest request,
        CancellationToken cancellationToken)
    {
        var gate = DurableProbeRegistry.GetOrAddGate(request.GateId);
        var result = await unitOfWork.ExecuteInTransactionAsync(
            ct =>
            {
                var item = DurableProbeRegistry.Create(
                    tenantContext.RequiredTenantId,
                    currentUser.UserId ?? Guid.Empty,
                    request.Name);
                _ = gate.NextExecution();
                durableWriter.Bind(AcceptedKind, item.Id);
                return Task.FromResult(Result.Success());
            },
            CommitPolicy.OnSuccess,
            cancellationToken);

        return result.ToAcceptedResult(this);
    }

    [HttpPost("global/created")]
    [Authorize]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [IdempotencyDurable]
    public async Task<IActionResult> CreateGlobal(
        [FromBody] DurableProbeHttpRequest request,
        CancellationToken cancellationToken)
    {
        // Ruta autenticada sin organización activa cuando se invoca con un token sin tenant o probada desde scope sin tenant.
        var gate = DurableProbeRegistry.GetOrAddGate(request.GateId);
        var result = await unitOfWork.ExecuteInTransactionAsync<Result<DurableProbeResponse>>(
            ct =>
            {
                var item = DurableProbeRegistry.Create(
                    tenantContext.TenantId,
                    currentUser.UserId ?? Guid.Empty,
                    request.Name);
                durableWriter.Bind(PlatformKind, item.Id);
                return Task.FromResult(Result.Success(new DurableProbeResponse(item.Id, item.Name, gate.NextExecution())));
            },
            CommitPolicy.OnSuccess,
            cancellationToken);

        return result.ToCreatedResult(this, value => $"/test/durable-idempotency/global/{value.Id:D}");
    }
}

public sealed record DurableProbeHttpRequest(Guid GateId, string Name, bool Rollback = false);

public sealed record DurableProbeResponse(Guid Id, string Name, int Execution);

internal sealed record DurableProbeItem(Guid Id, Guid? TenantId, Guid OwnerUserId, string Name);

internal sealed class DurableProbeGate
{
    private int executions;

    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Executions => Volatile.Read(ref executions);

    public int NextExecution() => Interlocked.Increment(ref executions);
}

internal static class DurableProbeRegistry
{
    private static readonly ConcurrentDictionary<Guid, DurableProbeItem> Items = new();
    private static readonly ConcurrentDictionary<Guid, DurableProbeGate> Gates = new();

    public static DurableProbeGate CreateGate(bool blocked = false)
    {
        var id = Guid.CreateVersion7();
        var gate = new DurableProbeGate();
        if (!blocked)
        {
            gate.Release.TrySetResult();
        }

        Gates[id] = gate;
        return gate;
    }

    public static (Guid Id, DurableProbeGate Gate) CreateIdentifiedGate(bool blocked = false)
    {
        var id = Guid.CreateVersion7();
        var gate = new DurableProbeGate();
        if (!blocked)
        {
            gate.Release.TrySetResult();
        }

        Gates[id] = gate;
        return (id, gate);
    }

    public static DurableProbeGate GetOrAddGate(Guid id) =>
        Gates.GetOrAdd(id, static _ =>
        {
            var gate = new DurableProbeGate();
            gate.Release.TrySetResult();
            return gate;
        });

    public static DurableProbeItem Create(Guid? tenantId, Guid ownerUserId, string name)
    {
        var item = new DurableProbeItem(Guid.CreateVersion7(), tenantId, ownerUserId, name);
        Items[item.Id] = item;
        return item;
    }

    public static DurableProbeItem? Find(Guid id) =>
        Items.TryGetValue(id, out var item) ? item : null;

    public static void Remove(Guid id) => Items.TryRemove(id, out _);
}

internal sealed class DurableCreatedProbeContributor(
    IPermissionService permissions,
    ICurrentUser currentUser,
    ITenantContext tenantContext) : IDurableIdempotencyContributor
{
    public string Kind => DurableIdempotencyTestController.CreatedKind;

    public async Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId
            || !await permissions.HasPermissionAsync(userId, Permissions.Roles.Read, cancellationToken))
        {
            return Error.Forbidden("General.Forbidden", "Forbidden.");
        }

        var item = DurableProbeRegistry.Find(targetId);
        if (item is null || item.TenantId != tenantContext.RequiredTenantId)
        {
            return Error.NotFound("Test.Durable.NotFound", "Target resource not found.");
        }

        return IdempotentReplayResponse.Json(
            Kind,
            item.Id,
            StatusCodes.Status201Created,
            new DurableProbeResponse(item.Id, item.Name, 1),
            $"/test/durable-idempotency/items/{item.Id:D}");
    }
}

internal sealed class DurableOkProbeContributor(ITenantContext tenantContext) : IDurableIdempotencyContributor
{
    public string Kind => DurableIdempotencyTestController.OkKind;

    public Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken cancellationToken)
    {
        var item = DurableProbeRegistry.Find(targetId);
        if (item is null || item.TenantId != tenantContext.RequiredTenantId)
        {
            return Task.FromResult<Result<IdempotentReplayResponse>>(
                Error.NotFound("Test.Durable.NotFound", "Target resource not found."));
        }

        return Task.FromResult<Result<IdempotentReplayResponse>>(
            IdempotentReplayResponse.Json(
                Kind,
                item.Id,
                StatusCodes.Status200OK,
                new DurableProbeResponse(item.Id, item.Name, 1)));
    }
}

internal sealed class DurableAcceptedProbeContributor(ITenantContext tenantContext) : IDurableIdempotencyContributor
{
    public string Kind => DurableIdempotencyTestController.AcceptedKind;

    public Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken cancellationToken)
    {
        var item = DurableProbeRegistry.Find(targetId);
        if (item is null || item.TenantId != tenantContext.RequiredTenantId)
        {
            return Task.FromResult<Result<IdempotentReplayResponse>>(
                Error.NotFound("Test.Durable.NotFound", "Target resource not found."));
        }

        return Task.FromResult<Result<IdempotentReplayResponse>>(
            IdempotentReplayResponse.Empty(Kind, item.Id, StatusCodes.Status202Accepted));
    }
}

internal sealed class DurablePlatformProbeContributor(
    ITenantContext tenantContext,
    ICurrentUser currentUser) : IDurableIdempotencyContributor
{
    public string Kind => DurableIdempotencyTestController.PlatformKind;

    public Task<Result<IdempotentReplayResponse>> ReplayAsync(Guid targetId, CancellationToken cancellationToken)
    {
        var item = DurableProbeRegistry.Find(targetId);
        if (item is null || item.TenantId != tenantContext.TenantId || item.OwnerUserId != currentUser.UserId)
        {
            return Task.FromResult<Result<IdempotentReplayResponse>>(
                Error.NotFound("Test.Durable.NotFound", "Target resource not found."));
        }

        return Task.FromResult<Result<IdempotentReplayResponse>>(
            IdempotentReplayResponse.Json(
                Kind,
                item.Id,
                StatusCodes.Status201Created,
                new DurableProbeResponse(item.Id, item.Name, 1),
                $"/test/durable-idempotency/global/{item.Id:D}"));
    }
}
