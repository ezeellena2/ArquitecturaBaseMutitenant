using System.Reflection;
using System.Runtime.CompilerServices;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>El adaptador de persistencia puede reconstruir la proyección, pero no emitir permisos ni leer credenciales.</summary>
public sealed class PlatformClassificationStoreContractTests
{
    [Fact]
    public void Infrastructure_can_implement_the_store_without_access_to_application_internals()
    {
        var port = typeof(IPlatformClassificationStore);
        Assert.True(port.IsVisible);
        Assert.DoesNotContain(port.Assembly.GetCustomAttributes<InternalsVisibleToAttribute>(),
            friend => friend.AssemblyName.StartsWith("ArquitecturaBaseMultitenant.Infrastructure", StringComparison.Ordinal));
        Assert.False(typeof(IPlatformClassificationReader).IsVisible);
        Assert.False(typeof(IOpenRouterUsageRepository).IsVisible);
        Assert.False(typeof(PlatformClassificationUsageWriter).IsVisible);
        Assert.Empty(typeof(RequestClassificationPermit).GetConstructors());
        Assert.NotNull(typeof(PlatformClassificationAuthorization).GetField(nameof(PlatformClassificationAuthorization.Purpose)));

        foreach (var method in port.GetMethods())
        {
            Assert.True(method.ReturnType.IsVisible);
            Assert.All(method.GetParameters(), parameter => Assert.True(parameter.ParameterType.IsVisible));
        }
    }

    [Fact]
    public void The_projection_carries_only_usage_metadata_and_an_opaque_connection_reference()
    {
        var visited = new HashSet<Type>();
        var texts = new List<string>();
        foreach (var method in typeof(IPlatformClassificationStore).GetMethods())
        {
            Inspect(method.ReturnType, method.Name);
            foreach (var parameter in method.GetParameters())
                Inspect(parameter.ParameterType, parameter.Name!);
        }

        Assert.Equal(["OpenRouterClassificationRoute.Model", "OpenRouterClassificationRoute.Provider",
            "OpenRouterUsageActor.Channel", "OpenRouterUsageBudget.Purpose", "OpenRouterUsageReceipt.Reference",
            "OpenRouterUsageRequest.Model", "OpenRouterUsageRequest.Purpose", "reference"], texts.Order(StringComparer.Ordinal));
        Assert.Contains(typeof(PlatformClassificationAuthorization), visited);
        Assert.Contains(typeof(OpenRouterUsageConnection), visited);

        void Inspect(Type type, string path)
        {
            if (type == typeof(string))
            {
                texts.Add(path);
                return;
            }
            if (type == typeof(int))
            {
                Assert.Equal("OpenRouterClassificationRoute.MaxTokens", path);
                return;
            }
            if (!visited.Add(type)) return;
            if (type == typeof(void) || type == typeof(Task) || type == typeof(CancellationToken)
                || type == typeof(Guid) || type == typeof(DateTime) || type == typeof(DateOnly)
                || type == typeof(bool) || type == typeof(uint) || type == typeof(Money) || type == typeof(Access)) return;
            if (type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(Task<>)
                || type.GetGenericTypeDefinition() == typeof(Nullable<>)))
            {
                Inspect(type.GetGenericArguments()[0], path);
                return;
            }

            Assert.Equal(typeof(PlatformClassificationStorage).Namespace, type.Namespace);
            Assert.True(type.IsVisible, path);
            if (type.IsEnum) return;
            Assert.Single(type.GetConstructors());
            foreach (var property in type.GetProperties())
                Inspect(property.PropertyType, $"{type.Name}.{property.Name}");
        }
    }

    [Fact]
    public void The_persisted_authorization_cannot_be_replaced_by_another_for_the_same_request()
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        var grant = bank.Add();
        var binding = bank.Store.Operations[grant.RequestId];
        var attempt = new OpenRouterUsageAttempt(grant.RequestId, grant.AuthorizationId, binding);
        var scope = bank.Store.Scope with { Allowed = binding.Request };
        var ledger = new OpenRouterUsageLedger(bank.Store.Budget, scope, null, null);
        var now = bank.Store.Clock.GetUtcNow().UtcDateTime;
        Assert.True(PlatformClassificationResolver.Authorized(attempt, ledger, now));

        var another = binding.Request with { Classification = grant with { AuthorizationId = Guid.CreateVersion7() } };
        var changed = ledger with { Current = scope with { Allowed = another } };
        Assert.False(PlatformClassificationResolver.Authorized(attempt, changed, now));
        Assert.Equal(nameof(OpenRouterUsageRequest), binding.Request.ToString());
    }
}
