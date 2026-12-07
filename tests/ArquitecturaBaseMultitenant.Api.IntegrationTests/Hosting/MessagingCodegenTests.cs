using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using JasperFx.RuntimeCompiler;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Wolverine;
using Wolverine.Attributes;
using Wolverine.Postgresql;
using Wolverine.Runtime;
using Wolverine.Runtime.Handlers;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>
/// ADR 0076 §4 y §9 (B5, KAN-439): comprueba que Wolverine no descubra por convención clases existentes terminadas en
/// <c>Handler</c>, y que el código C# generado para todos los adaptadores registrados (incluido un adaptador genérico
/// cerrado con <see cref="WolverineHandlerAttribute"/>) compile sin errores en un host dedicado.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class MessagingCodegenTests(ApiFactory factory)
{
    [Fact]
    public void Wolverine_compiles_all_registered_adapters_without_conventional_handler_leakage()
    {
        using var codegenHost = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.ConfigureWolverine(opts =>
                {
                    opts.RegisterMessageType(typeof(CodegenProbeMessage), "probe.codegen-check");
                    opts.PublishMessage<CodegenProbeMessage>().ToPostgresqlQueue(QueuesRegistration.WorkQueueName);
                    opts.Discovery.IncludeType(typeof(CodegenProbeAdapter<>).MakeGenericType(typeof(CodegenProbeMessage)));
                })));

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

    [WolverineHandler]
    public sealed class CodegenProbeAdapter<TMessage>
        where TMessage : class, IQueuedMessage
    {
        public Task HandleAsync(TMessage message, IMessageContext context, CancellationToken cancellationToken)
        {
            _ = message;
            _ = context;
            _ = cancellationToken;
            return Task.CompletedTask;
        }
    }
}
