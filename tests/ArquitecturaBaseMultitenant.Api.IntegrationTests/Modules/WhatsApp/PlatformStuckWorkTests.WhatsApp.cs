using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Platform;

/// <summary>La clasificación del canal distingue fallas del servicio, permisos y rechazos propios del destinatario.</summary>
public sealed partial class PlatformStuckWorkTests
{
    [Fact]
    public async Task Delivery_service_failures_include_exhausted_whatsapp_and_rejected_keys_only_for_their_channel()
    {
        await using var host = new ApiFactory { BackgroundJobs = false };
        await host.InitializeAsync();
        await using var scope = host.Services.CreateAsyncScope();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<OutboxOptions>>().Value;
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var start = now.AddMinutes(-3);
        OutboxMessage Send(HttpStatusCode status, int code, string channel = "whatsapp")
        {
            var row = OutboxMessage.Enqueue(channel, "private", start, discardAfterUtc: now.AddHours(1));
            var receipt = WhatsAppCloudClient.Classify(status, code);
            for (var attempt = 0; attempt < (receipt.IsRetryable ? 3 : 1); attempt++)
                CompleteAttempt(row, receipt, options);
            Assert.Null(row.NextAttemptAtUtc);
            return row;
        }

        var unavailable = Send(HttpStatusCode.ServiceUnavailable, 131016);
        var limited = Send(HttpStatusCode.TooManyRequests, 130429);
        var token = Send(HttpStatusCode.Unauthorized, 190);
        var permission = Send(HttpStatusCode.Forbidden, 10);
        var rejected = Send(HttpStatusCode.BadRequest, 131026);
        var wrongChannel = Send(HttpStatusCode.Unauthorized, 190, OutboxChannel.Email);
        await SaveAsync(scope.ServiceProvider, db => db.AddRange(unavailable, limited, token, permission, rejected, wrongChannel));
        var summary = await scope.ServiceProvider.GetRequiredService<IWorkSummaryReader>().ReadAsync(Ct);
        var row = Function(summary, "deliveries");
        Assert.True(row.NeedsAttention);
        Assert.Equal(4, row.Items);
    }
}
