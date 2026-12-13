using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// Las conversaciones (propias, de la organización y de Plataforma) y el catálogo de modelos hacen las mismas consultas
/// con 10 que con 100 filas (<c>docs/rules/rendimiento.md</c>, punto 2). Cada conversación cita una cuenta distinta,
/// que es lo que obliga a revisar su estado antes de mostrarla: así, buscarlo cuenta por cuenta se nota.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AssistantListQueryCountTests(ApiFactory factory)
{
    private const int Count = 110;
    private static CancellationToken Ct => AssistantTestData.Ct;

    [Fact]
    [ConstantQueryRoute("GET /api/me/assistant/conversations")]
    [ConstantQueryRoute("GET /api/organization/assistant/conversations")]
    public async Task Own_conversation_lists_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var recorder = new RequestSqlRecorder();
        await using var host = recorder.Attach(factory);
        using var client = Client(host);
        await AssistantTestData.PersonalAsync(factory, true);
        try
        {
            var person = await AccountJourney.RegisterAsync(host, client, Ct);
            await AssistantExecutionActorTests.AcceptNoticeAsync(client);
            var subjects = await SubjectAccountsAsync();
            await SeedConversationsAsync(await AssistantTestData.ActiveTenantAsync(client), person.UserId, Access.Consumer, subjects);
            await AssertCursorAsync(recorder, client, "GET /api/me/assistant/conversations", "/api/me/assistant/conversations");

            var organization = await OrganizationJourney.StageAsync(factory, person, "Conversaciones " + Guid.NewGuid().ToString("N")[..8], Ct);
            await AssistantTestData.EnableAsync(factory, organization);
            await SeedConversationsAsync(organization, person.UserId, Access.Business, subjects);
            await AccountJourney.AuthorizeAsync(client, "business", Ct, organization);
            await AssertCursorAsync(recorder, client, "GET /api/organization/assistant/conversations",
                "/api/organization/assistant/conversations");
        }
        finally
        {
            await AssistantTestData.PersonalAsync(factory, false);
        }
    }

    [Fact]
    [ConstantQueryRoute("GET /api/platform/assistant/conversations")]
    [ConstantQueryRoute("GET /api/platform/assistant/models")]
    public async Task Platform_conversation_and_model_lists_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var recorder = new RequestSqlRecorder();
        await using var host = recorder.Attach(factory);
        using var client = Client(host);
        var operatorAccount = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, operatorAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client, "/api/platform/assistant/notice");
        var prefix = "consultas-" + Guid.NewGuid().ToString("N")[..8];
        await SeedPlatformAsync(operatorAccount.UserId, prefix, await SubjectAccountsAsync());
        try
        {
            await AssertCursorAsync(recorder, client, "GET /api/platform/assistant/conversations",
                "/api/platform/assistant/conversations");
            await ConstantQueryCount.AssertAsync(recorder, "GET /api/platform/assistant/models",
                size => ConstantQueryCount.GetPageAsync(client, "/api/platform/assistant/models?search=" + prefix, size, Ct));
        }
        finally
        {
            // El catálogo es de toda la instalación: otras pruebas de la colección lo leen entero.
            await using var scope = factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantModelPrice>()
                .Where(model => model.ProviderModelId.StartsWith(prefix)).ExecuteDeleteAsync(Ct);
        }
    }

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task AssertCursorAsync(RequestSqlRecorder recorder, HttpClient client, string route, string path) =>
        await ConstantQueryCount.AssertAsync(recorder, route,
            size => ConstantQueryCount.GetPageAsync(client, path, size, Ct, "limit"));

    // Una cuenta activa por conversación: la página de 100 cita diez veces más cuentas distintas que la de 10.
    // Tienen que existir: una cuenta desconocida cuenta como borrada y esconde la conversación.
    private async Task<Guid[]> SubjectAccountsAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var users = services.GetRequiredService<IUserRepository>();
        var ids = new Guid[Count];
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            for (var index = 0; index < Count; index++)
                ids[index] = (await users.CreateAsync($"Citada {index:D3}", "es-AR", "America/Argentina/Buenos_Aires", token)).Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return ids;
    }

    private async Task SeedConversationsAsync(Guid tenantId, Guid ownerUserId, Access access, Guid[] subjects)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            for (var index = 1; index <= Count; index++)
            {
                var conversation = AssistantConversation.Create(ownerUserId, access, nowUtc.AddMinutes(-index));
                var message = AssistantMessage.Create(conversation.Id, "Assistant", "Complete", "Datos de una cuenta.", nowUtc.AddMinutes(-index));
                message.SetPrivacySubjects([subjects[index - 1]]);
                db.AddRange(conversation, message);
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    private async Task SeedPlatformAsync(Guid operatorId, string prefix, Guid[] subjects)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var price = new Money(1m, CurrencyCode.Create(AssistantContractPolicy.BillingCurrency).Value);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            db.Add(SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty, "Modelos de la prueba de consultas", nowUtc));
            for (var index = 1; index <= Count; index++)
            {
                var conversation = PlatformAssistantConversation.Create(operatorId, nowUtc.AddMinutes(-index));
                var message = PlatformAssistantMessage.Create(conversation.Id, "Assistant", "Complete", "Datos de una cuenta.", nowUtc.AddMinutes(-index));
                message.SetPrivacySubjects([subjects[index - 1]]);
                db.AddRange(conversation, message, AssistantModelPrice.Create(nameof(AssistantProvider.Anthropic),
                    $"{prefix}-{index:D3}", $"Modelo {index:D3}", price, price));
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }
}
