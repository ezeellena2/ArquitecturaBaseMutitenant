using System.Reflection;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// ADR 0077 §4 (KAN-458, KAN-459): todo <see cref="HttpClient"/> hacia proveedores externos en <c>src/</c> se registra
/// únicamente por <c>ExternalHttpClientExtensions</c> en <c>Infrastructure/Http/</c> (sin loggers crudos, sin redirecciones
/// automáticas y sin <c>CircuitBreaker</c> compartido entre organizaciones en <c>ServiceDefaults</c>).
/// </summary>
public sealed class ExternalHttpClientRegistrationTests
{
    private const string AllowedRegistrar = "ArquitecturaBaseMultitenant.Infrastructure.Http.ExternalHttpClientExtensions";

    private static readonly Assembly[] ProductionAssemblies =
    [
        Assembly.Load("ArquitecturaBaseMultitenant.Domain"),
        Assembly.Load("ArquitecturaBaseMultitenant.Application"),
        Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure"),
        Assembly.Load("ArquitecturaBaseMultitenant.Api"),
    ];

    [Fact]
    public void Only_ExternalHttpClientExtensions_calls_AddHttpClient_or_resilience_handlers_in_production_assemblies()
    {
        var calls = ProductionAssemblies.SelectMany(CallSites.Calls).ToArray();

        Assert.Contains(calls, call => call.Owner == AllowedRegistrar && call.Method == "AddHttpClient");

        var unauthorizedRegistrations = calls
            .Where(IsForbiddenDirectHttpClientRegistration)
            .Select(call => $"{call.Owner}.{call.OwnerMethod} -> {call.DeclaringType}.{call.Method}")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(unauthorizedRegistrations);
    }

    [Fact]
    public void ServiceDefaults_does_not_apply_global_HttpClient_resilience_or_circuit_breaker()
    {
        var path = Path.Combine(
            SolutionRoot.FullPath,
            "src",
            "ArquitecturaBaseMultitenant.ServiceDefaults",
            "Extensions.cs");
        var source = File.ReadAllText(path);

        Assert.Empty(FindForbiddenServiceDefaultsTokens(source));
    }

    [Fact]
    public void Detector_rejects_AddHttpClient_and_AddStandardResilienceHandler_outside_ExternalHttpClientExtensions()
    {
        var illegalAddHttpClient = new CallSites.Call(
            "ArquitecturaBaseMultitenant.Infrastructure.Modules.Other.OtherModule",
            "Microsoft.Extensions.DependencyInjection.HttpClientFactoryServiceCollectionExtensions",
            "AddHttpClient");
        var illegalResilience = new CallSites.Call(
            "ArquitecturaBaseMultitenant.Api.Program",
            "Microsoft.Extensions.DependencyInjection.ResilienceHttpClientBuilderExtensions",
            "AddStandardResilienceHandler");
        var legalRegistration = new CallSites.Call(
            AllowedRegistrar,
            "Microsoft.Extensions.DependencyInjection.HttpClientFactoryServiceCollectionExtensions",
            "AddHttpClient");

        Assert.True(IsForbiddenDirectHttpClientRegistration(illegalAddHttpClient));
        Assert.True(IsForbiddenDirectHttpClientRegistration(illegalResilience));
        Assert.False(IsForbiddenDirectHttpClientRegistration(legalRegistration));

        Assert.Equal(
            ["AddHttpClient", "AddStandardResilienceHandler"],
            FindForbiddenServiceDefaultsTokens("""
                // AddStandardResilienceHandler en un comentario no cuenta.
                builder.Services.AddHttpClient("ext").AddStandardResilienceHandler();
                """));
    }

    private static bool IsForbiddenDirectHttpClientRegistration(CallSites.Call call) =>
        call.Owner != AllowedRegistrar
        && (call.Method is "AddHttpClient" or "ConfigureHttpClientDefaults" or "AddStandardResilienceHandler" or "AddResilienceHandler");

    private static string[] FindForbiddenServiceDefaultsTokens(string csharpSource) =>
        SyntaxFactory.ParseTokens(csharpSource)
            .Where(token => token.IsKind(SyntaxKind.IdentifierToken)
                && token.ValueText is "AddHttpClient"
                    or "AddStandardResilienceHandler"
                    or "AddResilienceHandler")
            .Select(token => token.ValueText)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
}
