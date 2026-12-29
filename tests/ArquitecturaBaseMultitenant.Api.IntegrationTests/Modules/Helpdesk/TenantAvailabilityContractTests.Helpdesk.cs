using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Contracts;

/// <summary>Un pedido válido en mantenimiento no ocupa un lugar de subida ni consume la clave que permite reintentarlo.</summary>
public sealed partial class TenantAvailabilityContractTests
{
    [Fact]
    public async Task Maintenance_rejects_a_valid_helpdesk_request_without_spending_its_key_or_writing_and_then_accepts_it_once()
    {
        var owner = await api.OwnerAsync("Soporte en pausa", Ct);
        await EnableEveryModuleAsync(owner.TenantId);
        var reservations = await ReservationsAsync(owner.TenantId);
        var key = Guid.NewGuid().ToString("N");
        Task<HttpResponseMessage> SubmitAsync() => HelpdeskRequestPersistenceTests.SubmitAsync(owner.Client, key, "Falla de prueba");

        await using var scope = api.Factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(owner.TenantId, TenantKind.Business);
        var requests = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<HelpdeskRequest>()
            .Where(row => row.TenantId == owner.TenantId);

        api.Availability.Set(owner.TenantId, TenantAvailabilityState.Maintenance);
        using var denied = await SubmitAsync();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, denied.StatusCode);
        var problem = await denied.Content.ReadFromJsonAsync<JsonObject>(Ct);
        Assert.Equal(TenantErrors.MaintenanceCode, problem?["code"]?.GetValue<string>());
        Assert.DoesNotContain(owner.Account.UserId, api.SlotHolders);
        Assert.Equal(reservations, await ReservationsAsync(owner.TenantId));
        Assert.False(await requests.AnyAsync(Ct));

        api.Availability.Set(owner.TenantId, TenantAvailabilityState.Available);
        using var accepted = await SubmitAsync();
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        Assert.Contains(owner.Account.UserId, api.SlotHolders);
        var created = await accepted.Content.ReadFromJsonAsync<JsonObject>(Ct);
        Assert.Equal(created!["id"]!.GetValue<Guid>(), await requests.Select(row => row.Id).SingleAsync(Ct));
    }
}
