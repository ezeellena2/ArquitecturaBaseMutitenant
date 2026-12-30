using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>
/// B5 sin Asistente. La guarda y la política son reales. La clasificación, la apertura de la conexión
/// y el envío son dobles sin claves ni red. La reserva y la conciliación pertenecen a otro tramo.
/// </summary>
public sealed class OpenRouterExactConnectionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly OpenRouterUsageRequest Request =
        new("test.helpdesk.classification", "test-model", OpenRouterOwner.Organization);

    [Theory]
    [InlineData("missing")]
    [InlineData("revoked")]
    [InlineData("id")]
    [InlineData("version")]
    [InlineData("another-organization")]
    [InlineData("platform")]
    public async Task Replacing_the_connection_inside_the_attempt_blocks_dispatch_even_before_the_guard_checks_delivery(
        string change)
    {
        var operation = new Classification();
        var guard = new OpenRouterUsageGuard(operation);
        var binding = (await guard.ResolveAsync(Request, Ct)).Value;
        var original = Assert.IsType<OpenRouterUsageConnection>(operation.Current);
        var replacement = change switch
        {
            "missing" => null,
            "revoked" => original with { CanInfer = false },
            "id" => original with { Id = Guid.CreateVersion7() },
            "version" => original with { Version = original.Version + 1 },
            "another-organization" => original with { OrganizationId = Guid.CreateVersion7() },
            "platform" => original with { OrganizationId = null },
            _ => throw new ArgumentOutOfRangeException(nameof(change)),
        };

        var response = await guard.ExecuteAsync<string>(binding, (selected, ct) =>
        {
            // La autorización previa ya pasó. La apertura devuelve una referencia distinta o revocada.
            operation.Current = replacement;
            return operation.DispatchAsync(selected, ct);
        }, Ct);

        Assert.Equal(1, operation.Openings);
        Assert.Empty(operation.Sent);
        Assert.Equal(AccessErrors.Wrong, response.Error);
        Assert.Throws<InvalidOperationException>(() => response.Value);
        var retry = await guard.ExecuteAsync<string>(binding, operation.DispatchAsync, Ct);
        Assert.Equal(AccessErrors.Wrong, retry.Error);
        Assert.Equal(1, operation.Openings);
        Assert.Empty(operation.Sent);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_valid_new_version_cannot_receive_the_original_operations_result(
        bool rotateBeforeReturn, bool rotateBeforeLaterDelivery)
    {
        var operation = new Classification();
        var guard = new OpenRouterUsageGuard(operation);
        var binding = (await guard.ResolveAsync(Request, Ct)).Value;
        var original = Assert.IsType<OpenRouterUsageConnection>(operation.Current);
        var rotated = original with { Version = original.Version + 1 };

        var response = await guard.ExecuteAsync<string>(binding, async (selected, ct) =>
        {
            var result = await operation.DispatchAsync(selected, ct);
            if (rotateBeforeReturn) operation.Current = rotated;
            return result;
        }, Ct);

        if (rotateBeforeReturn)
        {
            Assert.Equal(AccessErrors.Wrong, response.Error);
            Assert.Throws<InvalidOperationException>(() => response.Value);
        }
        else Assert.Equal("classified", response.Value);

        if (rotateBeforeLaterDelivery) operation.Current = rotated;
        var delivery = await guard.RevalidateAsync(binding, Ct);
        if (rotateBeforeReturn || rotateBeforeLaterDelivery)
        {
            Assert.Equal(AccessErrors.Wrong, delivery.Error);
            var fresh = (await guard.ResolveAsync(Request, Ct)).Value;
            Assert.Equal(binding with { ConnectionVersion = rotated.Version }, fresh);
        }
        else Assert.True(delivery.IsSuccess);

        Assert.Equal(1, operation.Openings);
        Assert.Equal((operation.Id, binding, original), Assert.Single(operation.Sent));
    }

    private sealed class Classification : IOpenRouterUsageSource
    {
        private readonly OpenRouterUsageActor _actor =
            new(Guid.CreateVersion7(), Access.Business, Guid.CreateVersion7(), Guid.CreateVersion7(), "web");

        internal Classification() => Current = new(Guid.CreateVersion7(), _actor.OrganizationId, 1, true);

        internal Guid Id { get; } = Guid.CreateVersion7();
        internal OpenRouterUsageConnection? Current { get; set; }
        internal int Openings { get; private set; }
        internal List<(Guid Operation, OpenRouterUsageBinding Binding, OpenRouterUsageConnection Connection)> Sent { get; } = [];

        public Task<OpenRouterUsageScope?> ReadAsync(OpenRouterUsageRequest request, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Assert.Equal(Request, request);
            return Task.FromResult<OpenRouterUsageScope?>(Scope(Current));
        }

        private OpenRouterUsageScope Scope(OpenRouterUsageConnection? connection) =>
            new(_actor, Request, OperationAllowed: true, ChannelAllowed: true, OwnerAllowed: true, connection,
                new(new(_actor.OrganizationId, Request.Owner), _actor.UserId, 1, true, true));

        internal Task<Result<string>> DispatchAsync(OpenRouterUsageBinding binding, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Openings++;
            var opened = Current;
            // Verificar la misma referencia que se va a usar, sin buscar otra ni esperar entre ambos pasos.
            if (opened is null || OpenRouterUsagePolicy.Revalidate(binding, Scope(opened)).IsFailure)
                return Task.FromResult<Result<string>>(AccessErrors.Wrong);
            Sent.Add((Id, binding, opened));
            return Task.FromResult<Result<string>>("classified");
        }
    }
}
