using System.Reflection;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// La cola en manos de la prueba: guarda los avisos que le interesan con la hora en que vencen y los entrega por su consumidor cuando llega,
/// como el transporte. Los demás no se guardan. Nadie más los toma: lo que avanza en la prueba avanza porque alguien dejó un aviso.
/// Con <paramref name="soon"/>, los que vencen en ese rato cuentan como vencidos: una prueba con la hora real no los espera.
/// </summary>
internal sealed class SignalQueue(TimeProvider clock, TimeSpan soon, IReadOnlyCollection<Type> kept) : IMessageQueue
{
    private readonly Lock _gate = new();
    private readonly List<Signal> _pending = [];

    internal sealed record Signal(IQueuedMessage Message, DateTimeOffset DueAt);

    /// <summary>Las que todavía no se entregaron, la que vence antes primero.</summary>
    public IReadOnlyList<Signal> Pending
    {
        get { lock (_gate) return [.. _pending.OrderBy(signal => signal.DueAt)]; }
    }

    /// <summary>Cuántas copias atienden cada una a la vez, como si el transporte la entregara repetida.</summary>
    public int Copies { get; set; } = 1;

    /// <summary>Cuántas se entregaron de cada tipo.</summary>
    public Dictionary<Type, int> Delivered { get; } = [];

    /// <summary>Reemplaza la cola del host. El host tampoco escucha RabbitMQ: se quedaría con los avisos de otra prueba.</summary>
    public static void Install(IWebHostBuilder builder, TimeSpan soon, params Type[] kept)
    {
        builder.UseSetting("FileDispatch:Enabled", "false");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IMessageQueue>();
            services.AddSingleton(provider => new SignalQueue(provider.GetRequiredService<TimeProvider>(), soon, kept));
            services.AddSingleton<IMessageQueue>(provider => provider.GetRequiredService<SignalQueue>());
        });
    }

    public static SignalQueue Of(WebApplicationFactory<Program> host) => host.Services.GetRequiredService<SignalQueue>();

    public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage =>
        SendAsync(message, TimeSpan.Zero, cancellationToken);

    public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage
    {
        if (kept.Contains(typeof(TMessage)))
            lock (_gate) _pending.Add(new(message, clock.GetUtcNow() + delay));
        return Task.CompletedTask;
    }

    /// <summary>Se pierde la cola, como con el volumen de RabbitMQ; con una condición, solo esos avisos.</summary>
    public void Lose(Func<IQueuedMessage, bool>? which = null)
    {
        lock (_gate) _pending.RemoveAll(signal => which?.Invoke(signal.Message) ?? true);
    }

    /// <summary>
    /// Entrega en orden las que vencieron, con las que esas dejen. Con <paramref name="within"/>, antes también las que ya estaban y vencen en
    /// ese rato, sin las que dejen para más adelante. Una señal que vuelve sin parar corta la prueba.
    /// </summary>
    public async Task DeliverAsync(WebApplicationFactory<Program> host, CancellationToken ct, TimeSpan within = default)
    {
        const int max = 200;
        foreach (var signal in Pending.Where(signal => signal.DueAt <= clock.GetUtcNow() + within).ToArray())
            if (Remove(signal)) await ServeAsync(host, signal, ct);
        for (var delivered = 0; Pending is [var next, ..] && next.DueAt <= clock.GetUtcNow() + soon; delivered++)
        {
            Assert.True(delivered < max, $"The signals keep coming back: {next.Message}.");
            if (Remove(next)) await ServeAsync(host, next, ct);
        }
    }

    private Task ServeAsync(WebApplicationFactory<Program> host, Signal signal, CancellationToken ct) =>
        Task.WhenAll(Enumerable.Range(0, Copies).Select(_ => ConsumeAsync(host, signal.Message, ct)));

    /// <summary>Pasa el tiempo: cada una se entrega a su hora, y después corre <paramref name="meanwhile"/>, si hay algo más que atender.</summary>
    public async Task AdvanceAsync(WebApplicationFactory<Program> host, FakeTimeProvider time, TimeSpan by, CancellationToken ct,
        Func<Task>? meanwhile = null)
    {
        var until = time.GetUtcNow() + by;
        while (Pending is [var next, ..] && next.DueAt <= until)
        {
            if (next.DueAt > time.GetUtcNow()) time.SetUtcNow(next.DueAt);
            await DeliverAsync(host, ct);
            if (meanwhile is not null) await meanwhile();
        }
        time.SetUtcNow(until);
    }

    /// <summary>Como el transporte: el mensaje vuelve de su JSON y se consume en el alcance de su organización, o sin alcance en Plataforma.</summary>
    public static Task ConsumeAsync(WebApplicationFactory<Program> host, IQueuedMessage message, CancellationToken ct) =>
        (Task)typeof(SignalQueue).GetMethod(nameof(ConsumeAsAsync), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(message.GetType()).Invoke(null, [host, message, ct])!;

    private static async Task ConsumeAsAsync<TMessage>(WebApplicationFactory<Program> host, TMessage message, CancellationToken ct)
        where TMessage : class, IQueuedMessage
    {
        var received = JsonSerializer.Deserialize<TMessage>(JsonSerializer.Serialize(message))!;
        await using var scope = host.Services.CreateAsyncScope();
        using var organization = received.TenantId is { } tenantId
            ? scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId) : null;
        var result = await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<TMessage>>().ConsumeAsync(received, ct);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : string.Empty);
    }

    // Dos entregas a la vez no se llevan la misma.
    private bool Remove(Signal signal)
    {
        lock (_gate)
        {
            var index = _pending.FindIndex(pending => ReferenceEquals(pending, signal));
            if (index < 0) return false;
            _pending.RemoveAt(index);
            Delivered[signal.Message.GetType()] = Delivered.GetValueOrDefault(signal.Message.GetType()) + 1;
            return true;
        }
    }
}
