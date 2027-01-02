using System.Collections.Concurrent;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Anota a quién se le avisa que su pedido cambió, sin publicarlo.</summary>
internal sealed class HelpdeskNoticeRecorder : ILiveNoticeOutbox
{
    private readonly ConcurrentQueue<LiveNoticeDelivery> deliveries = new();

    public void Add(LiveNoticeAddress address, LiveNotice notice) => deliveries.Enqueue(new(address, notice));

    internal int Count(Guid request, Guid user) => deliveries.Count(item =>
        item.Notice == new LiveNotice(LiveNoticeKind.Helpdesk, request) && item.Address == LiveNoticeAddress.User(user));

    internal WebApplicationFactory<Program> Attach(WebApplicationFactory<Program> host) => host.WithWebHostBuilder(builder =>
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ILiveNoticeOutbox>();
            services.AddSingleton<ILiveNoticeOutbox>(this);
        }));
}
