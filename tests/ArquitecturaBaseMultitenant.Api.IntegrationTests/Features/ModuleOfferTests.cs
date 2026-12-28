using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Features;

/// <summary>La oferta es una decisión global y versionada. Sus cambios no apagan el acceso de nadie.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class ModuleOfferTests(ApiFactory factory)
{
    private const string Catalog = "/api/platform/modules";
    private const string Path = Catalog + "/test-business";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_first_offers_only_commit_one_reason_and_a_stale_update_cannot_replace_it()
    {
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IFeatureCatalog>(new TestFeatureCatalog()))));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, [PlatformPermissions.Modules.Manage], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);

        using var missing = await client.PutAsJsonAsync(Catalog + "/test-consumer",
            new { offered = true, version = 0, reason = "Personal" }, Ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        foreach (var body in new object[]
        {
            new { offered = true, version = 0, reason = "   " },
            new { offered = true, version = 0, reason = new string('x', 501) },
            new { version = 0, reason = "Sin decisión" },
            new { offered = true, reason = "Sin versión" },
        })
        {
            using var invalid = await client.PutAsJsonAsync(Path, body, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        var first = new { offered = true, version = 0, reason = "Primer anuncio" };
        var responses = await Task.WhenAll(client.PutAsJsonAsync(Path, first, Ct), client.PutAsJsonAsync(Path, first, Ct));
        using var accepted = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        using var conflict = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        var version = await SavedVersion.ReadAsync(accepted, Ct);
        using var removed = await client.PutAsJsonAsync(Path, new { offered = false, version, reason = "Retirar la oferta" }, Ct);
        var latest = await SavedVersion.ReadAsync(removed, Ct);
        Assert.NotEqual(version, latest);
        using var stale = await client.PutAsJsonAsync(Path, new { offered = true, version, reason = "Edición vieja" }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        using var read = await client.GetFromJsonAsync<JsonDocument>(Catalog, Ct);
        var modules = read!.RootElement.EnumerateArray().ToArray();
        Assert.Equal(2, modules.Length);
        var row = Assert.Single(modules, item => item.GetProperty("key").GetString() == "test-business");
        Assert.False(row.GetProperty("offered").GetBoolean());
        Assert.Equal(latest, row.GetProperty("version").GetUInt32());
        Assert.Equal("Retirar la oferta", row.GetProperty("lastChange").GetProperty("reason").GetString());
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var changes = await db.SecurityEvents.AsNoTracking().Where(item => item.ActorId == account.UserId
            && item.Type == SecurityEventType.ModuleOfferChanged).ToArrayAsync(Ct);
        Assert.Equal(2, changes.Length);
        var withdrawal = Assert.Single(changes, item => item.Reason == "Retirar la oferta");
        Assert.Null(withdrawal.TargetTenantId);
        using var diff = JsonDocument.Parse(withdrawal.Changes);
        Assert.False(diff.RootElement.GetProperty("moduleOffers.test-business.offered").GetProperty("after").GetBoolean());
    }
}
