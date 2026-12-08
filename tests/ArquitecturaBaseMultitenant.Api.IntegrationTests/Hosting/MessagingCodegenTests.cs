using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using JasperFx.RuntimeCompiler;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Wolverine.Runtime;
using Wolverine.Runtime.Handlers;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>
/// ADR 0076 §4 y §9 (B5 y B7, KAN-439): comprueba que Wolverine no descubra por convención clases existentes terminadas
/// en <c>Handler</c>, y que el código C# generado para todos los <see cref="QueuedMessageConsumerAdapter{TMessage}"/>
/// aportados por <see cref="IQueuedMessageContributor"/> compile sin errores en un host dedicado.
/// </summary>
public sealed class MessagingCodegenTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public void Wolverine_compiles_all_registered_adapters_without_conventional_handler_leakage()
    {
        using var codegenHost = factory.WithWebHostBuilder(builder =>
        {
            // ADR 0076 §9: incluso cuando appsettings trae Static, Testing compila los adaptadores dinámicamente en memoria.
            builder.UseSetting("Queues:TypeLoadMode", "Static");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IQueuedMessageContributor, CodegenProbeContributor>();
                services.AddScoped<IQueuedMessageConsumer<CodegenProbeMessage>, CodegenProbeConsumer>();
            });
        });

        var graph = codegenHost.Services.GetRequiredService<HandlerGraph>();
        Assert.NotNull(graph.ChainFor<CodegenProbeMessage>());

        // Ninguna clase *Handler de Api o Infrastructure (p. ej. AssistantProviderConnectHandler) entra por convención.
        Assert.All(graph.Chains, chain =>
            Assert.False(
                chain.MessageType.Namespace?.StartsWith("ArquitecturaBaseMultitenant.", StringComparison.Ordinal) == true
                && !typeof(IQueuedMessage).IsAssignableFrom(chain.MessageType),
                $"Se coló por descubrimiento convencional el tipo '{chain.MessageType.FullName}'."));

        var host = codegenHost.Services.GetRequiredService<IHost>();
        host.AssertAllGeneratedCodeCanCompile();

        var runtime = codegenHost.Services.GetRequiredService<IWolverineRuntime>();
        Assert.NotNull(runtime);
    }

    public sealed record CodegenProbeMessage(Guid? TenantId, Guid ItemId) : IQueuedMessage;

    public sealed class CodegenProbeContributor : IQueuedMessageContributor
    {
        public IEnumerable<QueuedMessageDefinition> Messages =>
        [
            QueuedMessageDefinition.For<CodegenProbeMessage>(
                "probe.codegen-check",
                [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5)],
                requiresKeyRing: true),
        ];
    }

    public sealed class CodegenProbeConsumer : IQueuedMessageConsumer<CodegenProbeMessage>
    {
        public Task<Result> ConsumeAsync(CodegenProbeMessage message, CancellationToken ct) =>
            Task.FromResult(Result.Success());
    }
}
