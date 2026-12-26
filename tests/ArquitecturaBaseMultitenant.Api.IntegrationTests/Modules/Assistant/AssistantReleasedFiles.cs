using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Files;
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

    /// <summary>
    /// Una grabación con su archivo: transcripta y nombrada en esa conversación o, sin ella, a medio transcribir y con ese cobro reservado.
    /// </summary>
    internal static object[] Recording(string storageKey, Guid owner, DateTime createdAtUtc, Guid? conversationId, Guid? operationId = null)
    {
        var file = StoredFile.Create(new StoredFileData(AssistantAudio.FileUse, storageKey, null, "audio.webm", "audio/webm", 3, new string('a', 64),
            null, null), createdAtUtc);
        var audio = AssistantAudio.Create(operationId ?? Guid.CreateVersion7(), Guid.CreateVersion7(), owner, file.Id, "fixture", createdAtUtc,
            createdAtUtc.AddMinutes(5));
        if (conversationId is { } conversation)
        {
            audio.Begin(createdAtUtc);
            audio.Finish("Hola");
            audio.Bind(conversation);
        }

        return [file, audio];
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

    /// <summary>
    /// Lo que hace la cola con un aviso, en el momento y con ese almacén. Los avisos que deja no salen: los tomaría la cola de la prueba, con el
    /// almacén de verdad.
    /// </summary>
    internal static async Task DeliverAsync(IServiceProvider services, Guid? tenantId, IFileStore store)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        using var tenant = tenantId is { } id ? provider.GetRequiredService<ITenantScope>().Enter(id) : null;
        var releases = ActivatorUtilities.CreateInstance<AssistantFileReleaseIssuer>(provider, new SilentQueue());
        var service = ActivatorUtilities.CreateInstance<AssistantRetentionService>(provider, store, releases);
        Assert.True((await service.ConsumeAsync(new DeleteReleasedAssistantFiles(tenantId), Ct)).IsSuccess);
    }
}
