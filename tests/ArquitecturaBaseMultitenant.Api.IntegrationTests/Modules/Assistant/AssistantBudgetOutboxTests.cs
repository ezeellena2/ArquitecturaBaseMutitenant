using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

[Collection(ApiTestGroup.Name)]
public sealed class AssistantBudgetOutboxTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static Money Usd(decimal amount) => new(amount, CurrencyCode.Create("USD").Value);

    [Fact]
    public async Task A_pending_own_key_alert_is_enqueued_once_for_the_real_verified_owner_across_two_hosts()
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var organizationId = await OrganizationJourney.StageAsync(factory, account, "Budget owner", Ct);
        var month = AssistantBudgetMonth.Create(organizationId, new DateOnly(2026, 10, 1), "America/Argentina/Buenos_Aires",
            new DateTime(2026, 10, 1, 3, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 1, 3, 0, 0, DateTimeKind.Utc));
        var alert = AssistantBudgetAlert.Create(organizationId, month.Id, AssistantKeyFunding.OwnKey, 80, Usd(80), Usd(100));
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ApplicationDbContext>().AddRange(month, alert);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }
        long before;
        using (var scope = factory.Services.CreateScope()) before = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
            .OutboxMessages.CountAsync(row => row.UserId == account.UserId, Ct);
        using var replica = factory.WithWebHostBuilder(_ => { });
        _ = replica.Services;
        var results = await Task.WhenAll(RetryAsync(factory.Services, alert.Id), RetryAsync(replica.Services, alert.Id));
        Assert.All(results, result => Assert.True(result.IsSuccess, result.Error.Code));
        using var read = factory.Services.CreateScope();
        var db = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.NotNull((await db.Set<AssistantBudgetAlert>().AsNoTracking().SingleAsync(row => row.Id == alert.Id, Ct)).EnqueuedAtUtc);
        Assert.Equal(before + 1, await db.OutboxMessages.CountAsync(row => row.UserId == account.UserId, Ct));
        Assert.True((await RetryAsync(factory.Services, alert.Id)).IsSuccess);
        Assert.Equal(before + 1, await db.OutboxMessages.CountAsync(row => row.UserId == account.UserId, Ct));

        // Tablero Mensajes, «Asistente: 80% del tope (su clave)»: la organización, el mes del tope y el enlace al uso.
        var protector = read.ServiceProvider.GetRequiredService<IPayloadProtector>();
        var email = Assert.Single((await db.OutboxMessages.AsNoTracking()
                .Where(row => row.UserId == account.UserId && row.Channel == "email" && row.EncryptedPayload != "").ToArrayAsync(Ct))
            .Select(row => JsonSerializer.Deserialize<EmailMessage>(protector.Unprotect(row.EncryptedPayload))!),
            message => message.Subject.Contains("Budget owner", StringComparison.Ordinal));
        Assert.Equal(account.Email.Value, email.To);
        Assert.Equal("El asistente de Budget owner usó el 80% del tope del mes", email.Subject);
        Assert.Contains("Si llega al tope, el asistente deja de responder hasta el 01/11/2026.", email.TextBody, StringComparison.Ordinal);
        Assert.Contains("Mes: 01/10/2026 – 31/10/2026", email.TextBody, StringComparison.Ordinal);
        Assert.Contains("Ver el uso: ", email.TextBody, StringComparison.Ordinal);
        Assert.Contains("/org/asistente/uso", email.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_alert_without_a_verified_owner_stays_pending()
    {
        var alert = AssistantBudgetAlert.Create(Guid.NewGuid(), Guid.NewGuid(), AssistantKeyFunding.OwnKey, 100, Usd(100), Usd(100));
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ApplicationDbContext>().Add(alert);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }
        await ActivatorUtilities.CreateInstance<AssistantBudgetAlertJob>(factory.Services).RunAsync(Ct);
        using var read = factory.Services.CreateScope();
        Assert.Null((await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantBudgetAlert>()
            .AsNoTracking().SingleAsync(row => row.Id == alert.Id, Ct)).EnqueuedAtUtc);
    }

    /// <summary>
    /// KAN-49 con dos versiones a la vez (ADR 0060): la anterior cierra un turno Personal que admitió la nueva y anota el aviso
    /// como de la organización del espacio personal, sin el alcance que no conoce. El mes es Personal: sale el aviso de Personas.
    /// </summary>
    [Fact]
    public async Task A_personal_month_alert_written_by_the_previous_version_goes_out_as_the_personal_one()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        using var client = AssistantTestData.Client(isolated);
        await AccountJourney.RegisterAsync(isolated, client, Ct);
        var personalId = await AssistantTestData.ActiveTenantAsync(client);
        using var operatorClient = AssistantTestData.Client(isolated);
        var operatorAccount = await AccountJourney.RegisterAsync(isolated, operatorClient, Ct);
        await PlatformOperators.GrantAsync(isolated.Services, operatorAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(operatorClient, "platform", Ct);
        using (var current = await operatorClient.GetFromJsonAsync<JsonDocument>("/api/platform/settings", Ct))
        {
            var settings = current!.RootElement;
            using var saved = await operatorClient.PutAsJsonAsync("/api/platform/settings", new
            {
                consumerSignup = settings.GetProperty("consumerSignup").GetString(),
                businessSignup = settings.GetProperty("businessSignup").GetString(),
                maxOwnedOrganizations = settings.GetProperty("maxOwnedOrganizations").GetInt32(),
                salesEmail = "ventas@example.test",
                supportEmail = "soporte.plataforma@example.test",
                version = settings.GetProperty("version").GetUInt32(),
                reason = "Correo de soporte para el aviso de Personas",
            }, Ct);
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        }
        var month = AssistantBudgetMonth.CreatePersonal(new DateOnly(2027, 2, 1),
            new DateTime(2027, 2, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2027, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        var alert = AssistantBudgetAlert.Create(personalId, month.Id, AssistantKeyFunding.PlatformKey, 80, Usd(8), Usd(10));
        Assert.Equal(AssistantBudgetScope.Business, alert.Scope);
        using (var scope = isolated.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ApplicationDbContext>().AddRange(month, alert);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }

        Assert.True((await RetryAsync(isolated.Services, alert.Id)).IsSuccess);
        using var read = isolated.Services.CreateScope();
        var db = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var protector = read.ServiceProvider.GetRequiredService<IPayloadProtector>();
        var email = Assert.Single((await db.OutboxMessages.AsNoTracking()
                .Where(row => row.UserId == null && row.Channel == "email" && row.EncryptedPayload != "").ToArrayAsync(Ct))
            .Select(row => JsonSerializer.Deserialize<EmailMessage>(protector.Unprotect(row.EncryptedPayload))!),
            message => message.To == "soporte.plataforma@example.test");
        Assert.StartsWith("Personas usó el", email.Subject, StringComparison.Ordinal);
        Assert.Contains("El espacio personal de todas las cuentas", email.TextBody, StringComparison.Ordinal);
        Assert.DoesNotContain("clave de la plataforma", email.TextBody, StringComparison.Ordinal);
        Assert.Contains("/plataforma/asistente/uso", email.TextBody, StringComparison.Ordinal);
    }

    private static async Task<Result> RetryAsync(IServiceProvider provider, Guid id)
    {
        using var scope = provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IAssistantBudgetAlertService>().RetryAsync(id, Ct);
    }
}
