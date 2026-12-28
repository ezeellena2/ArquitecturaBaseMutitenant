using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>El cierre de una falla del servicio sigue visible aunque el canal agote los intentos en menos de diez minutos.</summary>
public sealed partial class PlatformStuckWorkTests
{
    [Fact]
    public async Task Delivery_service_failures_survive_five_smtp_535_replies_for_a_day_after_closure()
    {
        await using var host = new ApiFactory { BackgroundJobs = false };
        await host.InitializeAsync();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero));
        await using var measured = host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(clock);
            // Insertamos un envío ya cerrado. La señal de drenaje de un alta nueva no debe quedar pendiente al adelantar el reloj.
            services.Replace(ServiceDescriptor.Singleton<IMessageQueue, SilentQueue>());
        }));
        await using var scope = measured.Services.CreateAsyncScope();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<OutboxOptions>>().Value;
        var summary = scope.ServiceProvider.GetRequiredService<IWorkSummaryReader>();
        var start = clock.GetUtcNow();
        var message = Delivery(start.UtcDateTime, start.UtcDateTime.AddDays(2));
        var payload = JsonSerializer.Serialize(new EmailMessage("recipient@example.test", "Subject", "Body", "Body"));
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await using var server = new ScriptedSmtpServer(auth: "535 5.7.8 Authentication failed");
            using var transport = server.Transport(new EmailHealth());
            var receipt = await new EmailChannelSender(transport).SendWithReceiptAsync(payload, Ct);
            Assert.Equal(EmailChannelSender.CredentialsRejectedCode, receipt.SafeCode);
            CompleteAttempt(message, receipt, options);
        }
        Assert.Null(message.NextAttemptAtUtc);
        Assert.Equal(start.UtcDateTime.AddSeconds(450), message.ClosedAtUtc);
        await SaveAsync(scope.ServiceProvider, db => db.Add(message));

        foreach (var minutes in new[] { 8, 11, 60, 1441 })
        {
            clock.SetUtcNow(start.AddMinutes(minutes));
            var row = Function(await summary.ReadAsync(Ct), "deliveries");
            Assert.True(row.NeedsAttention);
            Assert.Equal(1, row.Items);
            Assert.Equal(message.ClosedAtUtc, row.SinceUtc);
        }
        clock.SetUtcNow(start.AddDays(1).AddMinutes(8));
        Assert.Equal(0, Function(await summary.ReadAsync(Ct), "deliveries").Items);
    }

    [Fact]
    public async Task Delivery_service_failures_count_exhausted_attempts_but_not_recipients_or_uncertain_outcomes()
    {
        await using var host = new ApiFactory { BackgroundJobs = false };
        await host.InitializeAsync();
        await using var scope = host.Services.CreateAsyncScope();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<OutboxOptions>>().Value;
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        OutboxMessage Mail() => Delivery(now.AddMinutes(-8), now.AddHours(1));
        var unsent = Mail();
        var unreadable = Mail();
        var exhausted = Mail();
        var rejected = Mail();
        var uncertain = Mail();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            CompleteAttempt(unsent, OutboxDeliveryReceipt.Rejected(EmailChannelSender.NotSentCode, true), options);
            CompleteAttempt(unreadable, OutboxDeliveryReceipt.Rejected(OutboxDeliveryProcessor.NotStartedCode, true), options);
        }
        CompleteAttempt(exhausted, OutboxDeliveryReceipt.Rejected(EmailChannelSender.NotSentCode, true), options);
        Assert.Equal(OutboxClaimResult.Exhausted, exhausted.TryClaim(Guid.NewGuid(), now, TimeSpan.FromMinutes(1), 1));
        CompleteAttempt(rejected, OutboxDeliveryReceipt.Rejected(EmailChannelSender.RecipientRejectedCode, false), options);
        CompleteAttempt(uncertain, OutboxDeliveryReceipt.Uncertain(EmailChannelSender.UncertainCode), options);
        await SaveAsync(scope.ServiceProvider, db => db.AddRange(unsent, unreadable, exhausted, rejected, uncertain));
        var summary = await scope.ServiceProvider.GetRequiredService<IWorkSummaryReader>().ReadAsync(Ct);
        Assert.Equal(3, Function(summary, "deliveries").Items);
    }

    private static void CompleteAttempt(OutboxMessage message, OutboxDeliveryReceipt receipt, OutboxOptions options)
    {
        var due = message.NextAttemptAtUtc!.Value;
        var lease = Guid.NewGuid();
        var attempts = options.MaxAttemptsFor(message.Channel);
        Assert.Equal(OutboxClaimResult.Claimed, message.TryClaim(lease, due, TimeSpan.FromSeconds(options.LeaseSeconds), attempts));
        Assert.True(message.TryComplete(lease, receipt.Outcome, null, receipt.SafeCode, due,
            TimeSpan.FromSeconds(options.RetryBaseDelaySeconds), attempts));
    }
}
