using System.Collections.Concurrent;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Anota a quién se le avisa que su pedido cambió, sin publicarlo. Como el real, descarta lo que se revierte.</summary>
internal sealed class HelpdeskNoticeRecorder
{
    private readonly ConcurrentQueue<LiveNoticeDelivery> deliveries = new();

    internal int Count(Guid request, Guid user) => deliveries.Count(item =>
        item.Notice == new LiveNotice(LiveNoticeKind.Helpdesk, request) && item.Address == LiveNoticeAddress.User(user));

    internal WebApplicationFactory<Program> Attach(WebApplicationFactory<Program> host) => host.WithWebHostBuilder(builder =>
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ILiveNoticeOutbox>();
            services.AddScoped<ILiveNoticeOutbox>(provider => new Outbox(deliveries, provider.GetRequiredService<IAfterCommit>()));
        }));

    private sealed class Outbox(ConcurrentQueue<LiveNoticeDelivery> deliveries, IAfterCommit afterCommit) : ILiveNoticeOutbox
    {
        public void Add(LiveNoticeAddress address, LiveNotice notice) =>
            afterCommit.Add(() => deliveries.Enqueue(new(address, notice)));
    }
}
