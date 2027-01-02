using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Una copia de la Api que se detiene justo antes de guardar, con la acción ya preparada y la clave reservada, hasta que la prueba la
/// suelta. Así el cruce entre copias pasa siempre en el mismo punto, sin esperas de reloj.
/// </summary>
internal sealed class HeldActionWriters : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(1);
    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _resume = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal WebApplicationFactory<Program> Host { get; }

    internal HeldActionWriters(ApiFactory factory) => Host = With(factory, async () =>
    {
        _reached.TrySetResult();
        await _resume.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);
    });

    internal Task ReachedAsync() => _reached.Task.WaitAsync(Limit, TestContext.Current.CancellationToken);

    internal void Resume() => _resume.TrySetResult();

    /// <summary>Otra copia que corre <paramref name="beforeWrite"/> antes de cada guardado, del chat y de MCP.</summary>
    internal static WebApplicationFactory<Program> With(ApiFactory factory, Func<Task> beforeWrite) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => Wrap(services, beforeWrite, () => Task.CompletedTask)));

    /// <summary>Corre algo justo antes y justo después de cada guardado. Lo de después ya encuentra el cambio confirmado en la base.</summary>
    internal static void Wrap(IServiceCollection services, Func<Task> beforeWrite, Func<Task> afterWrite)
    {
        Decorate<IAssistantActionWriter>(services, inner => new Writer(inner, beforeWrite, afterWrite));
        Decorate<IMcpActionWriter>(services, inner => new McpWriter(inner, beforeWrite, afterWrite));
    }

    /// <summary>La reserva parece de una copia que se cortó: pasa el tope sin esperar quince minutos.</summary>
    internal static async Task AgeReservationAsync(ApiFactory factory, Guid key)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand("""
            UPDATE platform."IdempotencyKeys" SET "CreatedAtUtc" = "CreatedAtUtc" - interval '20 minutes'
            WHERE "Key" = @key AND "ResponseStatusCode" IS NULL
            """, connection);
        command.Parameters.AddWithValue("key", key);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
    }

    public void Dispose()
    {
        Resume();
        Host.Dispose();
    }

    private static void Decorate<TService>(IServiceCollection services, Func<TService, TService> wrap) where TService : class
    {
        foreach (var registration in services.Where(row => row.ServiceType == typeof(TService)).ToArray())
        {
            services.Remove(registration);
            services.AddScoped(provider => wrap((TService)ActivatorUtilities.CreateInstance(provider, registration.ImplementationType!)));
        }
    }

    private sealed class Writer(IAssistantActionWriter inner, Func<Task> beforeWrite, Func<Task> afterWrite) : IAssistantActionWriter
    {
        public IReadOnlyList<string> SaveRoutes => inner.SaveRoutes;

        public async Task<Result<AssistantActionWriteResult>> WriteAsync(object request, CancellationToken cancellationToken)
        {
            await beforeWrite();
            var written = await inner.WriteAsync(request, cancellationToken);
            await afterWrite();
            return written;
        }
    }

    private sealed class McpWriter(IMcpActionWriter inner, Func<Task> beforeWrite, Func<Task> afterWrite) : IMcpActionWriter
    {
        public IReadOnlyList<string> SaveRoutes => inner.SaveRoutes;

        public async Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken ct)
        {
            await beforeWrite();
            var written = await inner.WriteAsync(request, ct);
            await afterWrite();
            return written;
        }
    }
}
