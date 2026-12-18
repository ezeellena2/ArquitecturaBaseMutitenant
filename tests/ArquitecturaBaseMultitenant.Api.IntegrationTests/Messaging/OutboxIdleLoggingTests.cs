using System.Collections.Concurrent;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// Comprueba que un drenaje o un rescate sin mensajes no genere registros informativos en reposo.
/// </summary>
// Una base propia evita que las altas de otros casos de la colección dejen avisos reales en esta cola vacía.
public sealed class OutboxIdleLoggingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Empty_drain_and_idle_rescue_do_not_write_information_logs()
    {
        var logs = new CapturingLoggerProvider();
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Messaging:Outbox:DrainInBackground", "true");
            builder.ConfigureLogging(logging => logging.AddProvider(logs));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IChannelSender>();
                services.AddScoped<IChannelSender, UnusedSender>();
            });
        });
        using var _ = host.CreateClient();

        var ct = TestContext.Current.CancellationToken;
        var drain = host.Services.GetRequiredService<IOutboxDrain>();
        Assert.Equal(0, await drain.ProcessOnceAsync([new UnusedSender()], ct));
        await using (var safetyScope = host.Services.CreateAsyncScope())
        {
            await safetyScope.ServiceProvider.GetRequiredService<StartupRecoveryCoordinator>().ExecuteAsync(startedAtUtc: null, ct);
        }

        Assert.DoesNotContain(logs.Entries, entry =>
            (entry.Category == typeof(OutboxDispatchService).FullName
             || entry.Category == typeof(OutboxDrainService).FullName
             || entry.Category == typeof(OutboxSafetyNetParticipant).FullName
             || entry.Category == typeof(AccountRecoverySafetyNetParticipant).FullName
             || entry.Category == typeof(StartupRecoveryCoordinator).FullName)
            && entry.Level == LogLevel.Information);
    }

    private sealed class UnusedSender : IChannelSender
    {
        public string Key => "outbox-idle-test";

        public Task SendAsync(string payload, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<(string Category, LogLevel Level)> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(this, categoryName);

        public void Dispose() { }

        private sealed class CapturingLogger(CapturingLoggerProvider owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
                Exception? exception, Func<TState, Exception?, string> formatter) =>
                owner.Entries.Enqueue((category, logLevel));
        }
    }
}
