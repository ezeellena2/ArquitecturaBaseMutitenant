using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// KAN-113, el turno de cada envío por el camino real de encolado: un código de ingreso, que se pide sin acceso, no tiene
/// organización y espera en el turno compartido (ADR 0066 §6). Las difusiones y las respuestas de una organización, con su
/// organización, las prueba <c>WhatsAppBroadcastTests</c>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class OutboxOrganizationTurnTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_login_code_asked_without_an_access_is_queued_without_an_organization()
    {
        using var registered = Client();
        var account = await AccountJourney.RegisterAsync(factory, registered, Ct);
        using var anonymous = Client();
        // El código del alta, ya usado, queda antes de la ventana del ingreso nuevo, como en PlatformFactorJourney.
        await using (var setup = factory.Services.CreateAsyncScope())
            await setup.ServiceProvider.GetRequiredService<ApplicationDbContext>().LoginCodes
                .Where(code => code.Destination == account.Email.Value)
                .ExecuteUpdateAsync(setters => setters.SetProperty(code => code.CreatedAtUtc, code => code.CreatedAtUtc.AddHours(-1)), Ct);

        using (var requested = await AccountJourney.PostAsync(anonymous, "/api/auth/login-code", new { email = account.Email.Value }, Ct))
            Assert.Equal(HttpStatusCode.Accepted, requested.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var code = Assert.Single(await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
            .Where(message => message.UserId == account.UserId && message.Priority == OutboxPriority.Reply && message.DiscardAfterUtc != null)
            .ToArrayAsync(Ct));
        Assert.Null(code.TenantId);
    }

    private HttpClient Client() =>
        factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
}
