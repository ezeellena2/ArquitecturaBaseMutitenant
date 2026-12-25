using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Api.Contracts.Auth;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Organization;

/// <summary>
/// «Reenviar» o «Revocar» una invitación mientras otra persona la resuelve. Las dos esperan y la leen recién después: ven cómo quedó y no
/// deshacen lo que ya se confirmó.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class InvitationRaceTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Si alguien acaba de quitar a la persona, reenviar no la vuelve a invitar ni le manda otro enlace.</summary>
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
        var email = NewEmail();
        if (withAccount)
        {
            using var invitedClient = Client(factory);
            email = (await AccountJourney.RegisterAsync(factory, invitedClient, Ct)).Email.Value;
        }

        (var tenantId, var invitationId, memberId) = await InviteAsync(client, email);
        var messages = await MessagesAsync(tenantId);
        var version = (await client.GetFromJsonAsync<JsonElement>($"/api/users/{memberId}", Ct)).GetProperty("version").GetUInt32();

        var (removed, resent) = await hold.RaceAsync(host.Services,
            () => OutcomeAsync(client.DeleteAsync($"/api/users/{memberId}?version={version}", Ct)),
            () => OutcomeAsync(AccountJourney.PostAsync(client, $"/api/users/invitations/{invitationId}/resend", new { }, Ct)), Ct);

        Assert.True(hold.SecondWaited, "Reenviar no esperó a quien quita a la persona.");
        Assert.Equal(("204", $"400 {InvitationErrors.Invalid.Code}"), (await removed, await resent));
        Assert.Equal((MemberStatus.Removed, InvitationStatus.Revoked), await StateAsync(tenantId, memberId));
        Assert.Equal(messages, await MessagesAsync(tenantId));
    }

    /// <summary>Si la persona acaba de aceptar, revocar responde que ya la usó y no la deja adentro con la invitación revocada.</summary>
    [Fact]
    public async Task Revoking_while_the_person_is_accepting_does_not_undo_it()
    {
        var memberId = Guid.Empty;
        var hold = new CommitHold(context => context.ChangeTracker.Entries<Member>().Any(entry => entry.Entity.Id == memberId
            && entry.Entity.Status == MemberStatus.Active));
        await using var host = factory.WithWebHostBuilder(hold.Install);
        using var client = Client(host);
        (var tenantId, var invitationId, memberId) = await InviteAsync(client, NewEmail());
        var token = await TokenAsync(tenantId);
        using var recipient = Client(host);
        using var antiforgery = await recipient.GetAsync("/api/auth/external/google/antiforgery", Ct);
        recipient.DefaultRequestHeaders.Add("RequestVerificationToken",
            (await antiforgery.Content.ReadFromJsonAsync<GoogleSignupAntiforgeryHttpResponse>(Ct))!.RequestToken);

        var (accepted, revoked) = await hold.RaceAsync(host.Services,
            () => OutcomeAsync(AccountJourney.PostAsync(recipient, "/api/invitations/accept", new { token, acceptedTerms = true }, Ct)),
            () => OutcomeAsync(client.DeleteAsync($"/api/users/invitations/{invitationId}", Ct)), Ct);

        Assert.True(hold.SecondWaited, "Revocar no esperó a quien acepta.");
        Assert.Equal(("200", $"409 {InvitationErrors.AlreadyUsed.Code}"), (await accepted, await revoked));
        Assert.Equal((MemberStatus.Active, InvitationStatus.Accepted), await StateAsync(tenantId, memberId));
    }

    private static string NewEmail() => $"a-la-vez-{Guid.NewGuid():N}@example.test";

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    /// <summary>Una organización nueva con ese correo invitado. El cliente queda con la sesión de su Dueña.</summary>
    private async Task<(Guid TenantId, Guid InvitationId, Guid MemberId)> InviteAsync(HttpClient client, string email)
    {
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Invitación a la vez", Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        using var issued = await AccountJourney.PostAsync(client, "/api/users/invitations",
            new { email, roleIds = Array.Empty<Guid>(), companies = Array.Empty<object>() }, Ct);
        Assert.True(issued.IsSuccessStatusCode, await issued.Content.ReadAsStringAsync(Ct));
        var invitationId = (await issued.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("invitationId").GetGuid();
        return (tenantId, invitationId, await ReadAsync(tenantId, context => context.Invitations
            .Where(invitation => invitation.Id == invitationId).Select(invitation => invitation.MemberId).SingleAsync(Ct)));
    }

    /// <summary>El enlace del único correo de la organización, que es el de la invitación.</summary>
    private async Task<string> TokenAsync(Guid tenantId)
    {
        var payload = await ReadAsync(tenantId, context => context.OutboxMessages.Where(message => message.TenantId == tenantId)
            .Select(message => message.EncryptedPayload).SingleAsync(Ct));
        var email = JsonSerializer.Deserialize<EmailMessage>(factory.Services.GetRequiredService<IPayloadProtector>().Unprotect(payload))!;
        return Regex.Match(email.TextBody, "/invitacion#(?<token>[A-Za-z0-9_-]+)").Groups["token"].Value;
    }

    /// <summary>Cómo quedaron la persona y su única invitación.</summary>
    private Task<(MemberStatus, InvitationStatus)> StateAsync(Guid tenantId, Guid memberId) => ReadAsync(tenantId, async context => (
        await context.Members.Where(member => member.Id == memberId).Select(member => member.Status).SingleAsync(Ct),
        await context.Invitations.Where(invitation => invitation.MemberId == memberId).Select(invitation => invitation.Status).SingleAsync(Ct)));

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
