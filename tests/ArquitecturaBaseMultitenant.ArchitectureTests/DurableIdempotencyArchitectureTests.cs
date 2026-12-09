using System.Reflection;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// ADR 0077 §3 y <c>docs/rules/idempotencia.md</c> (KAN-457, KAN-459): todo uso nuevo de
/// <see cref="IdempotencyMode.DurableReference"/> usa la pieza común del núcleo (<c>DurableIdempotencyBindings</c> +
/// <see cref="DurableIdempotencyAdapter"/> + <see cref="IDurableIdempotencyContributor"/>) sin agregar columnas
/// <c>IdempotencyKey</c> ni <c>BodyHash</c> en tablas de negocio ni crear adaptadores durables paralelos fuera de los dos
/// históricos congelados.
/// </summary>
public sealed class DurableIdempotencyArchitectureTests
{
    private static readonly string CoreDurableAdapter = typeof(DurableIdempotencyAdapter).FullName!;

    private static readonly HashSet<string> AllowedHttpDigestEntityTypes = new(StringComparer.Ordinal)
    {
        "ArquitecturaBaseMultitenant.Domain.Idempotency.DurableIdempotencyBindingBase",
        "ArquitecturaBaseMultitenant.Infrastructure.Idempotency.IdempotencyKey",
        // Dos únicos usos históricos previos a KAN-457 congelados por ADR 0077 §3:
        "ArquitecturaBaseMultitenant.Domain.Authentication.PlatformFactorOperation",
        "ArquitecturaBaseMultitenant.Domain.Assistant.AssistantDurableOperationBase",
    };

    private static readonly HashSet<string> AllowedDurableReferenceVerifiers = new(StringComparer.Ordinal)
    {
        CoreDurableAdapter,
        // Adaptadores históricos previos a KAN-457 congelados por ADR 0077 §3 (PlatformFactorOperations y AssistantDurableOperations):
        "ArquitecturaBaseMultitenant.Api.Idempotency.PlatformFactorDurableAdapter",
        "ArquitecturaBaseMultitenant.Api.Idempotency.PlatformReauthenticationDurableAdapter",
        "ArquitecturaBaseMultitenant.Api.Modules.Assistant.AssistantDurableAdapter",
    };

    [Fact]
    public void Domain_and_persisted_entities_do_not_add_IdempotencyKey_or_BodyHash_columns_outside_the_core_engine()
    {
        var domainTypes = typeof(Entity).Assembly.GetTypes()
            .Where(type => type is { IsClass: true }
                && type.FullName?.StartsWith("ArquitecturaBaseMultitenant.Domain.", StringComparison.Ordinal) == true);
        var mappedEntities = ArchitectureModel.EntityTypes().Select(entity => entity.ClrType);

        var violations = domainTypes
            .Concat(mappedEntities)
            .Distinct()
            .SelectMany(FindHttpIdempotencyColumnViolations)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void DurableReference_endpoints_use_DurableIdempotencyAdapter_or_the_two_frozen_historical_adapters()
    {
        var violations = typeof(ControllerResultExtensions).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && type.IsSubclassOf(typeof(ControllerBase)))
            .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Public))
            .Where(HasDisallowedDurableReferenceVerifier)
            .Where(method => !ClosedStageNo501ContractTests.IsTemporaryPlaceholder(method))
            .Select(method => $"{method.DeclaringType?.FullName}.{method.Name}")
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(violations);
    }

    [Fact]
    public void Detector_rejects_business_entities_with_IdempotencyKey_or_BodyHash_and_custom_durable_verifiers()
    {
        Assert.Equal(
            [
                $"{typeof(SyntheticBusinessEntityWithHttpColumns).FullName}.BodyHash",
                $"{typeof(SyntheticBusinessEntityWithHttpColumns).FullName}.IdempotencyKey",
            ],
            FindHttpIdempotencyColumnViolations(typeof(SyntheticBusinessEntityWithHttpColumns)).Order(StringComparer.Ordinal));
        Assert.Empty(FindHttpIdempotencyColumnViolations(typeof(CleanBusinessEntity)));

        Assert.True(HasDisallowedDurableReferenceVerifier(
            typeof(FixtureController).GetMethod(nameof(FixtureController.CustomParallelDurableAdapter))!));
        Assert.False(HasDisallowedDurableReferenceVerifier(
            typeof(FixtureController).GetMethod(nameof(FixtureController.SharedCoreDurableAdapter))!));
    }

    private static IEnumerable<string> FindHttpIdempotencyColumnViolations(Type type)
    {
        var owner = type.FullName ?? type.Name;
        if (AllowedHttpDigestEntityTypes.Contains(owner))
        {
            yield break;
        }

        foreach (var property in type.GetProperties(
                     BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (property.Name is "IdempotencyKey" or "BodyHash")
            {
                yield return $"{owner}.{property.Name}";
            }
        }
    }

    private static bool HasDisallowedDurableReferenceVerifier(MethodInfo method)
    {
        if (method.GetCustomAttribute<IdempotentAttribute>(inherit: true)?.Mode != IdempotencyMode.DurableReference)
        {
            return false;
        }

        var verifierName = method.GetCustomAttribute<IdempotencyDurableAttribute>(inherit: true)?.VerifierType?.FullName;
        return verifierName is null || !AllowedDurableReferenceVerifiers.Contains(verifierName);
    }

    private sealed class SyntheticBusinessEntityWithHttpColumns
    {
        public Guid IdempotencyKey { get; init; }

        public string BodyHash { get; init; } = string.Empty;
    }

    private sealed class CleanBusinessEntity
    {
        public Guid Id { get; init; }
    }

    private sealed class SyntheticCustomDurableVerifier : IIdempotentRequestVerifier
    {
        public Task<Result<IdempotentReference?>> ValidateAsync(
            IdempotentRequest request,
            CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success<IdempotentReference?>(null));
    }

    private sealed class FixtureController : ControllerBase
    {
        [HttpPost("custom")]
        [Idempotent(Mode = IdempotencyMode.DurableReference)]
        [IdempotencyDurable(typeof(SyntheticCustomDurableVerifier))]
        public static StatusCodeResult CustomParallelDurableAdapter() => new(StatusCodes.Status201Created);

        [HttpPost("core")]
        [Idempotent(Mode = IdempotencyMode.DurableReference)]
        [IdempotencyDurable(typeof(DurableIdempotencyAdapter))]
        public static StatusCodeResult SharedCoreDurableAdapter() => new(StatusCodes.Status201Created);
    }
}
