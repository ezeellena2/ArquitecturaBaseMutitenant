using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Tras comprobar la liberación del adjunto, entrega el aviso y verifica la limpieza en su organización.</summary>
internal static class HelpdeskFileDeletion
{
    internal static async Task DeliverAsync(WebApplicationFactory<Program> host, Guid tenant, Guid fileId, CancellationToken ct)
    {
        var queue = SignalQueue.Of(host);
        var deletion = Assert.IsType<DeleteStoredFiles>(Assert.Single(queue.Pending).Message);
        Assert.Equal(tenant, deletion.TenantId);
        Assert.Equal(fileId, Assert.Single(deletion.FileIds));
        await queue.DeliverAsync(host, ct);
        Assert.Equal(1, queue.Delivered[typeof(DeleteStoredFiles)]);
        Assert.Empty(queue.Pending);

        await using var scope = host.Services.CreateAsyncScope();
        using var access = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenant);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Set<StoredFile>().AnyAsync(file => file.Id == fileId, ct));
    }
}
