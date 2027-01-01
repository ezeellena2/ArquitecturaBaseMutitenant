using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>La primera réplica confirma el alta y pierde el turno antes del transporte. La segunda recupera el recibo.</summary>
public sealed partial class HelpdeskChatDeliveryTests
{
    private static async Task<ServiceRequestReplyKey> CommitWithoutSendingAsync(IServiceProvider root, IServiceProvider other,
        Guid tenant, Probe probe)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var dispatch = services.GetRequiredService<IOutboxDispatchService>();
        await using var abandoned = other.CreateAsyncScope();
        var oldDispatch = abandoned.ServiceProvider.GetRequiredService<IOutboxDispatchService>();
        var original = (await oldDispatch.ClaimNextAsync([ServiceRequestReplyKey.Channel], Ct)).Value;
        Assert.NotNull(original);
        Assert.True((await oldDispatch.ReleaseAsync(original.MessageId, original.LeaseId, Ct)).IsSuccess);
        var claim = (await dispatch.ClaimNextAsync([ServiceRequestReplyKey.Channel], Ct)).Value;
        Assert.NotNull(claim);
        Assert.Null(claim.TenantId);
        var payload = services.GetRequiredService<IPayloadProtector>().Unprotect(claim.EncryptedPayload);
        var key = JsonSerializer.Deserialize<ServiceRequestReplyKey>(payload);
        Assert.NotNull(key);
        Assert.Equal(JsonSerializer.Serialize(key), payload);
        // Una réplica demorada conoce el mismo ID y contenido, pero ya perdió la reserva.
        Assert.Equal(original.MessageId, claim.MessageId);
        Assert.NotEqual(original.LeaseId, claim.LeaseId);
        Assert.Null((await oldDispatch.ClaimNextAsync([ServiceRequestReplyKey.Channel], Ct)).Value);
        var sender = Assert.Single(abandoned.ServiceProvider.GetServices<IChannelSender>(), item => item.Key == claim.Channel);
        var stale = await Assert.IsAssignableFrom<IChannelReceiptSender>(sender)
            .SendWithReceiptAsync(payload, null, original.MessageId, original.LeaseId, Ct);
        Assert.False(stale.IsAccepted || stale.IsRetryable || stale.IsUncertain);
        probe.AssertEmpty();
        Assert.Equal(0, probe.Downloads);
        await using (var check = HelpdeskPermissionChange.Open(root, tenant))
            Assert.False(await check.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<HelpdeskRequest>().AnyAsync(Ct));

        var route = await services.GetRequiredService<IWhatsAppServiceRequestReader>().ReadAsync(key, claim.MessageId, Ct);
        Assert.NotNull(route);
        Assert.Equal(claim.LeaseId, route.LeaseId);
        var source = services.GetRequiredService<IServiceRequestReplySource>();
        var reply = await source.PrepareAsync(key, route.Contact, route.Language, Ct);
        Assert.NotNull(reply);
        Assert.Contains("Recibimos", reply.Text);
        Assert.True((await dispatch.ReleaseAsync(claim.MessageId, claim.LeaseId, Ct)).IsSuccess);
        return key;
    }

    private static async Task DrainOneAsync(IServiceProvider root)
    {
        Assert.Equal(1, await DrainAsync(root));
        Assert.Equal(0, await DrainAsync(root));
    }

    private static async Task<int> DrainAsync(IServiceProvider root)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var sender = Assert.Single(services.GetServices<IChannelSender>(), row => row.Key == ServiceRequestReplyKey.Channel);
        return await services.GetRequiredService<OutboxDeliveryProcessor>().ProcessOnceAsync([sender], Ct);
    }

    private sealed class Probe(string numberId, string phone) : IChannelReceiptSender, IWhatsAppMediaClient
    {
        private readonly ConcurrentQueue<WhatsAppOutboundMessage> _sent = new();
        private readonly byte[] _content = ContractExamplePhoto.Create();
        private int _downloads;
        public const string Photo = "941739205147";
        public string NumberId => numberId;
        public string Key => "whatsapp";
        public int Downloads => Volatile.Read(ref _downloads);
        private string Digest => Convert.ToBase64String(SHA256.HashData(_content));
        public object Image => new { type = "image", image = new { id = Photo, mime_type = "image/png", sha256 = Digest } };

        public void Install(IServiceCollection services)
        {
            services.AddKeyedScoped<IChannelReceiptSender>(ServiceRequestReplyKey.Channel, (_, _) => this);
            services.RemoveAll<IWhatsAppMediaClient>();
            services.AddSingleton<IWhatsAppMediaClient>(this);
        }

        public WhatsAppOutboundMessage Next()
        {
            Assert.True(_sent.TryDequeue(out var sent));
            AssertEmpty();
            Assert.Equal(phone, sent.To);
            Assert.Equal(numberId, sent.PhoneNumberId);
            return sent;
        }

        public void AssertEmpty() => Assert.Empty(_sent);

        public Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, Guid? organizationId, Guid messageId,
            CancellationToken cancellationToken)
        {
            Assert.Null(organizationId);
            Assert.NotEqual(Guid.Empty, messageId);
            _sent.Enqueue(JsonSerializer.Deserialize<WhatsAppOutboundMessage>(payload)!);
            return Task.FromResult(OutboxDeliveryReceipt.Accepted("wamid.fake." + messageId.ToString("N")));
        }

        public async Task<WhatsAppMediaDownloadResult<T>> DownloadAsync<T>(string mediaId, string phoneNumberId, string token,
            Func<WhatsAppMediaDownload, CancellationToken, Task<T>> consume, CancellationToken ct)
        {
            Assert.Equal(numberId, phoneNumberId);
            Assert.Equal(Photo, mediaId);
            Interlocked.Increment(ref _downloads);
            using var body = new MemoryStream(_content, writable: false);
            var value = await consume(new(mediaId, "image/png", body.Length, Digest, body), ct);
            return new(WhatsAppMediaOutcome.Success, value);
        }

        public Task<WhatsAppMediaUploadResult> UploadAsync(string phoneNumberId, string token, Stream content, string mediaType,
            string fileName, CancellationToken ct) => throw new NotSupportedException();

        public Task SendAsync(string payload, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
