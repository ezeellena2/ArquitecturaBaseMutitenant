using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// KAN-706: el turno de una organización se encola en la transacción del productor. Si esa transacción no se confirma, el
/// sobre se deshace con ella y la marca también: el siguiente productor encola enseguida, sin esperar los ~30 minutos de la
/// marca huérfana. Si se confirma, la marca queda y el siguiente no encola otro.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppTurnMarkRollbackTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_rollback_after_queueing_releases_the_mark_and_the_next_producer_queues_at_once()
    {
        var tenantId = Guid.NewGuid();

        var rolledBack = await SendAsync(tenantId, commit: false);
        Assert.NotNull(rolledBack);
        Assert.Empty(await ChatMediaTurns.QueuedAsync(factory, tenantId, Ct));

        var committed = await SendAsync(tenantId, commit: true);
        Assert.NotNull(committed);
        var queued = Assert.Single(await ChatMediaTurns.QueuedAsync(factory, tenantId, Ct));
        Assert.Equal(committed.TurnId, queued.TurnId);

        // La marca del turno confirmado queda: otro productor no encola un segundo turno.
        Assert.Null(await SendAsync(tenantId, commit: true));
        Assert.Single(await ChatMediaTurns.QueuedAsync(factory, tenantId, Ct));
        await ChatMediaTurns.LoseAsync(factory, tenantId, Ct);
    }

    private async Task<DownloadChatMedia?> SendAsync(Guid tenantId, bool commit)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        DownloadChatMedia? sent = null;
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            sent = await scope.ServiceProvider.GetRequiredService<IOrganizationTurnQueue>()
                .TrySendAsync(id => new DownloadChatMedia(tenantId, id), TimeSpan.Zero, ct);
            return commit ? Result.Success() : Result.Failure(Error.Conflict("Test.Rollback", "Rollback."));
        }, CommitPolicy.OnSuccess, Ct);
        return sent;
    }
}
