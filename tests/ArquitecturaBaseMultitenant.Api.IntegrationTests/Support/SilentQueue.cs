using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>Una cola que recibe todo y no entrega nada: la prueba consume lo que quiere, cuando quiere, sin que otro lo tome en el medio.</summary>
internal sealed class SilentQueue : IMessageQueue
{
    public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage => Task.CompletedTask;

    public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage =>
        Task.CompletedTask;
}
