using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>Invita desde Usuarios y abre una sesión nueva con el código de ingreso que acepta la invitación pendiente.</summary>
internal static class MembershipInvitation
{
    internal static async Task<(Guid InvitationId, Guid MemberId)> InviteAsync(ApiFactory factory, HttpClient owner,
        Guid tenantId, string email, Guid[] roleIds, CancellationToken ct)
    {
        using var issued = await AccountJourney.PostAsync(owner, "/api/users/invitations",
            new { email, roleIds, companies = Array.Empty<object>() }, ct);
        Assert.True(issued.StatusCode == HttpStatusCode.Created, await issued.Content.ReadAsStringAsync(ct));
        var invitationId = (await issued.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("invitationId").GetGuid();
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var memberId = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Invitations
            .Where(row => row.Id == invitationId).Select(row => row.MemberId).SingleAsync(ct);
        return (invitationId, memberId);
    }

    internal static async Task AcceptByLoginAsync(ApiFactory factory, HttpClient newClient, string email, CancellationToken ct)
    {
        await RecoveryJourney.AgeCodesAsync(factory, email, ct);
        using var requested = await AccountJourney.PostAsync(newClient, "/api/auth/login-code", new { email }, ct);
        Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);
        var code = await PickupCodeReader.ReadAsync(factory.Services, email, ct);
        using var verified = await AccountJourney.PostAsync(newClient, "/api/auth/login-code/verify",
            new { email, code, returnUrl = "/connect/authorize?client_id=web&access=business" }, ct);
        Assert.True(verified.StatusCode == HttpStatusCode.OK, await verified.Content.ReadAsStringAsync(ct));
    }
}
