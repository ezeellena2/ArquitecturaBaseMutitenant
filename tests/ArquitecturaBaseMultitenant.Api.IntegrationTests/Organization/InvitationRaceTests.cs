using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Organization;

/// <summary>
/// «Quitar» y «Reenviar» a la vez sobre la misma persona invitada. Reenviar espera a quien la quita y lee la invitación recién después: ve
/// que ya no está pendiente, así que no la vuelve a invitar ni le manda otro enlace.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class InvitationResendRaceTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Resending_while_the_person_is_being_removed_does_not_invite_them_again(bool withAccount)
    {
        var memberId = Guid.Empty;
        var hold = new CommitHold(context => context.ChangeTracker.Entries<Member>().Any(entry => entry.Entity.Id == memberId
            && entry.Entity.Status == MemberStatus.Removed));
        await using var host = factory.WithWebHostBuilder(hold.Install);
        using var client = Client(host);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Quitar y reenviar", Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        var email = $"a-la-vez-{Guid.NewGuid():N}@example.test";
        if (withAccount)
        {
            using var invitedClient = Client(factory);
            email = (await AccountJourney.RegisterAsync(factory, invitedClient, Ct)).Email.Value;
        }

        using var issued = await AccountJourney.PostAsync(client, "/api/users/invitations",
            new { email, roleIds = Array.Empty<Guid>(), companies = Array.Empty<object>() }, Ct);
        Assert.True(issued.IsSuccessStatusCode, await issued.Content.ReadAsStringAsync(Ct));
        var invitationId = (await issued.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("invitationId").GetGuid();
        memberId = await ReadAsync(tenantId, context => context.Invitations.Where(invitation => invitation.Id == invitationId)
            .Select(invitation => invitation.MemberId).SingleAsync(Ct));
        var messages = await MessagesAsync(tenantId);
        var version = (await client.GetFromJsonAsync<JsonElement>($"/api/users/{memberId}", Ct)).GetProperty("version").GetUInt32();

        var (removed, resent) = await hold.RaceAsync(host.Services,
            () => OutcomeAsync(client.DeleteAsync($"/api/users/{memberId}?version={version}", Ct)),
            () => OutcomeAsync(AccountJourney.PostAsync(client, $"/api/users/invitations/{invitationId}/resend", new { }, Ct)), Ct);

        Assert.True(hold.SecondWaited, "Reenviar no esperó a quien quita a la persona.");
        Assert.Equal(("204", $"400 {InvitationErrors.Invalid.Code}"), (await removed, await resent));
        Assert.Equal(MemberStatus.Removed, await ReadAsync(tenantId, context => context.Members.Where(member => member.Id == memberId)
            .Select(member => member.Status).SingleAsync(Ct)));
        Assert.Equal([InvitationStatus.Revoked], await ReadAsync(tenantId, context => context.Invitations
            .Where(invitation => invitation.MemberId == memberId).Select(invitation => invitation.Status).ToArrayAsync(Ct)));
        Assert.Equal(messages, await MessagesAsync(tenantId));
    }

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    /// <summary>El estado de la respuesta, con su código si falló.</summary>
    private static async Task<string> OutcomeAsync(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        return response.IsSuccessStatusCode ? $"{(int)response.StatusCode}"
            : $"{(int)response.StatusCode} {(await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString()}";
    }

    private Task<int> MessagesAsync(Guid tenantId) =>
        ReadAsync(tenantId, context => context.OutboxMessages.CountAsync(message => message.TenantId == tenantId, Ct));

    private async Task<T> ReadAsync<T>(Guid tenantId, Func<ApplicationDbContext, Task<T>> read)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await read(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }
}
