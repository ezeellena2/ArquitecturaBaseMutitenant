using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Features;

/// <summary>VP-02 y VP-05. La segunda conexión espera el bloqueo de la primera antes de decidir con la misma versión.</summary>
public sealed partial class PlatformModuleRequestTests
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Approving_races_with_withdrawing_the_offer_or_canceling_the_request(bool withdrawOffer, bool approveFirst)
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        var activations = new ActivationRecorder();
        // Retener antes del primer UPDATE impide que el bloqueo de la propia fila oculte la falta del consultivo.
        var hold = new CommitHold(db => db.ChangeTracker.Entries<ModuleRequest>().Any(row => row.State == EntityState.Modified)
            || db.ChangeTracker.Entries<ModuleOffer>().Any(row => row.State == EntityState.Modified), beforeSaving: true);
        using var host = isolated.WithWebHostBuilder(builder =>
        {
            hold.Install(builder);
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<IFeatureCatalog>(new TestFeatureCatalog()));
                services.AddSingleton<IModuleActivationObserver>(activations);
            });
        });
        HttpClient Client() => host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var owner = Client();
        var member = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenantId = await OrganizationJourney.StageAsync(host, member, "Taller Córdoba", Ct);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, tenantId);
        using var manager = Client();
        var op = await AccountJourney.RegisterAsync(host, manager, Ct);
        await PlatformOperators.GrantAsync(host.Services, op.UserId, [PlatformPermissions.Modules.Manage], Ct);
        await AccountJourney.AuthorizeAsync(manager, "platform", Ct);

        var offerVersion = await OfferAsync(manager, true, 0);
        var id = await RequestAsync(owner);
        var version = (await PendingAsync(manager, id)).GetProperty("version").GetUInt32();
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var emails = db.OutboxMessages.Where(message => message.UserId == member.UserId && message.Channel == OutboxChannel.Email);
        var before = await emails.CountAsync(Ct);

        Task<HttpResponseMessage> ApproveAsync() => PlatformJourney.PostAsync(manager, $"{Requests}/{id:D}/approve",
            new { version, reason = "Habilitar el módulo" }, Ct);
        Task<HttpResponseMessage> CompeteAsync() => withdrawOffer
            ? manager.PutAsJsonAsync(Catalog + "/" + Key, new { offered = false, version = offerVersion, reason = "Retirar la oferta" }, Ct)
            : owner.DeleteAsync($"{Organization}/requests/{id:D}?version={version}", Ct);

        var (first, second) = approveFirst
            ? await hold.RaceAsync(host.Services, ApproveAsync, CompeteAsync, Ct)
            : await hold.RaceAsync(host.Services, CompeteAsync, ApproveAsync, Ct);
        using var approval = await (approveFirst ? first : second);
        using var other = await (approveFirst ? second : first);
        Assert.True(hold.SecondWaited);
        if (approveFirst) await SavedVersion.ReadAsync(approval, Ct);
        else if (withdrawOffer) await ProblemAsync(approval, HttpStatusCode.Conflict, ModuleRequestErrors.NotAllowedCode);
        else Assert.Equal(HttpStatusCode.Conflict, approval.StatusCode);
        if (withdrawOffer) await SavedVersion.ReadAsync(other, Ct);
        else Assert.Equal(approveFirst ? HttpStatusCode.Conflict : HttpStatusCode.NoContent, other.StatusCode);

        var pending = await db.ModuleRequests.AsNoTracking().SingleAsync(row => row.Id == id, Ct);
        Assert.Equal(approveFirst ? ModuleRequestState.Approved : withdrawOffer ? ModuleRequestState.Pending : ModuleRequestState.Canceled,
            pending.State);
        if (withdrawOffer && !approveFirst) Assert.Equal(version, pending.Version);
        Assert.Equal(!withdrawOffer, await db.ModuleOffers.Where(row => row.FeatureKey == Key).Select(row => row.IsOffered).SingleAsync(Ct));
        var grants = await db.TenantFeatures.AsNoTracking().Where(row => row.TenantId == tenantId && row.FeatureKey == Key).ToArrayAsync(Ct);
        Assert.Equal(before + (approveFirst ? 1 : 0), await emails.CountAsync(Ct));
        if (approveFirst)
        {
            var grant = Assert.Single(grants);
            Assert.Equal(TenantFeatureSource.Approved, grant.Source);
            Assert.True(grant.Enabled);
            Assert.Equal((tenantId, Key), Assert.Single(activations.Calls));
        }
        else
        {
            Assert.Empty(grants);
            Assert.Empty(activations.Calls);
        }
    }

    private sealed class ActivationRecorder : IModuleActivationObserver
    {
        internal ConcurrentQueue<(Guid TenantId, string Key)> Calls { get; } = new();

        public Task OnModuleActivatedAsync(Guid tenantId, string featureKey, CancellationToken cancellationToken)
        {
            Calls.Enqueue((tenantId, featureKey));
            return Task.CompletedTask;
        }
    }
}
