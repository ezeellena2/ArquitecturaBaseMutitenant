using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>Archivos de verdad en el almacén de la prueba, para comprobar que un borrado los saca por RabbitMQ (trabajo 19).</summary>
internal static class AssistantReleasedFiles
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal static async Task<string> StoreAsync(IServiceProvider services)
    {
        await using var content = new MemoryStream([1, 2, 3]);
        var stored = await services.GetRequiredService<IFileStore>().PutAsync(new FileObject(Guid.NewGuid(), "application/pdf", 3, "assistant"), content, Ct);
        await services.GetRequiredService<IFileStoreMaintenance>().ConfirmAsync(stored.StorageKey, "assistant", Ct);
        Assert.True(IsStored(services, stored.StorageKey));
        return stored.StorageKey;
    }

    internal static bool IsStored(IServiceProvider services, string storageKey) =>
        File.Exists(Path.Combine(services.GetRequiredService<IOptions<LocalFileStoreOptions>>().Value.RootPath, storageKey));

    /// <summary>Espera a que la cola los saque del almacén, sin correr la limpieza diaria.</summary>
    internal static async Task AssertGoneAsync(IServiceProvider services, params string[] storageKeys)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(TimeSpan.FromSeconds(60));
        foreach (var key in storageKeys)
            while (IsStored(services, key)) await Task.Delay(100, limit.Token);
    }

    /// <summary>Lo que hace la cola con el aviso, en el momento y, si hace falta, con otro almacén.</summary>
    internal static async Task DeliverAsync(IServiceProvider services, Guid? tenantId, IFileStore? store = null)
    {
        await using var scope = services.CreateAsyncScope();
        using var tenant = tenantId is { } id ? scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(id) : null;
        var service = store is null
            ? scope.ServiceProvider.GetRequiredService<IAssistantRetentionService>()
            : ActivatorUtilities.CreateInstance<AssistantRetentionService>(scope.ServiceProvider, store);
        Assert.True((await service.ConsumeAsync(new DeleteReleasedAssistantFiles(tenantId), Ct)).IsSuccess);
    }
}
