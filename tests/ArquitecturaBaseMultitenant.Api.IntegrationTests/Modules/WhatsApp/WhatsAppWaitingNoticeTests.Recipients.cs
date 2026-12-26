using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Quién empieza a recibir un aviso que esperaba sin a quién mandárselo, y qué señales deja ese cambio.</summary>
public sealed partial class WhatsAppWaitingNoticeTests
{
    /// <summary>
    /// El aviso va al correo principal. Quien entró con el teléfono y verifica un correo todavía no tiene dónde recibirlo: sale cuando ese
    /// correo pasa a ser el principal, porque lo elige o porque quita el teléfono.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_verified_email_wakes_the_notice_once_it_becomes_the_primary_one(bool removesPhone)
    {
        await using var world = new WaitingNoticeWorld(factory);
        var desk = await world.OrganizationAsync(Ct);
        var phoneId = await UseOnlyThePhoneAsync(world, desk.Account.UserId);
        var team = await desk.TeamAsync(10, Ct);
        await desk.WaitAsync(team, minutesAgo: 15, Ct);

        var email = $"{Guid.NewGuid():N}@example.test";
        var emailId = await VerifyEmailAsync(world, desk.Client, email);
        await world.DeliverAsync(Ct);
        Assert.Empty(await EmailsAsync(world.Host, email));
        Assert.False(await desk.IsMarkedAsync(team, Ct));

        using var changed = removesPhone
            ? await desk.Client.DeleteAsync($"/api/me/login-methods/{phoneId}", Ct)
            : await desk.Client.PutAsJsonAsync($"/api/me/login-methods/{emailId}/primary", new { }, Ct);
        Assert.True(changed.StatusCode == HttpStatusCode.NoContent, await changed.Content.ReadAsStringAsync(Ct));
        await world.DeliverAsync(Ct);
        Assert.Single(await EmailsAsync(world.Host, email));
        Assert.True(await desk.IsMarkedAsync(team, Ct));
    }

    /// <summary>La cuenta queda como la de quien se registró con el teléfono: verificado, principal y sin ningún correo.</summary>
    private static async Task<Guid> UseOnlyThePhoneAsync(WaitingNoticeWorld world, Guid userId)
    {
        var phone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
        var method = LoginMethod.CreatePhone(userId, phone);
        Assert.True(method.Verify(world.Now.UtcDateTime).IsSuccess);
        Assert.True(method.MakePrimary().IsSuccess);
        await using var scope = world.Host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var methods = services.GetRequiredService<ILoginMethodRepository>();
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await methods.ClearPrimaryAsync(userId, ct);
            foreach (var email in await methods.ListByUserIdAsync(userId, ct)) methods.Remove(email);
            methods.Add(method);
            await services.GetRequiredService<IUserRepository>().SetPrimaryContactAsync(userId, null, phone, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        return method.Id;
    }

    /// <summary>Suma un correo en «Mi cuenta» y lo verifica con el código que recibe.</summary>
    private static async Task<Guid> VerifyEmailAsync(WaitingNoticeWorld world, HttpClient client, string email)
    {
        using var added = await AccountJourney.PostAsync(client, "/api/me/login-methods", new { email }, Ct);
        Assert.True(added.StatusCode == HttpStatusCode.Accepted, await added.Content.ReadAsStringAsync(Ct));
        var methodId = (await added.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("methodId").GetGuid();
        var code = await PickupCodeReader.ReadAsync(world.Host.Services, email, Ct);
        using var verified = await AccountJourney.PostAsync(client, $"/api/me/login-methods/{methodId}/verify", new { code }, Ct);
        Assert.True(verified.IsSuccessStatusCode, await verified.Content.ReadAsStringAsync(Ct));
        return methodId;
    }
}
