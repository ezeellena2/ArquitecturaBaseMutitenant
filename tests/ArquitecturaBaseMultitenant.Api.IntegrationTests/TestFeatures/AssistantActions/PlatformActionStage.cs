using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;

/// <summary>
/// El Asistente de Plataforma con operadores reales, su segundo factor y el modelo simulado. Califica los cambios de Plataforma solo
/// acá: la lista que se publica sigue sin ellos.
/// </summary>
internal sealed class PlatformActionStage : IAsyncDisposable
{
    internal static readonly string[] PlatformActions =
        ["tenants.approve", "tenants.reject", "tenants.suspend", "tenants.reactivate", "tenants.close"];
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal const string Root = "/api/platform/assistant";
    private const string Question = "Prepará el cambio o armá un reporte de organizaciones";
    internal AssistantTurnTestSession Session { get; private init; } = null!;
    internal HttpClient Client => Session.Client;

    internal static async Task<PlatformActionStage> CreateAsync(Action<IWebHostBuilder>? configure = null, params string[] moduleActions)
    {
        var session = await AssistantTurnTestSession.CreateAsync("platform", configure: builder =>
        {
            configure?.Invoke(builder);
            builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton(provider =>
                new AssistantActionQualifications([.. provider.GetRequiredService<IAssistantProviderCatalog>().InitialModels
                    .SelectMany(model => PlatformActions.Concat(moduleActions).Select(action => new AssistantActionQualification(action, 1, model.ProviderModelId,
                        new DateOnly(2027, 1, 2), new Money(0.01m, CurrencyCode.Create("USD").Value))))]))));
        });
        session.Provider.Release();
        return new PlatformActionStage { Session = session };
    }

    /// <summary>Otro operador, con su propia sesión y su segundo factor.</summary>
    internal async Task<(AccountJourney Account, HttpClient Client)> OperatorAsync()
    {
        var client = AssistantTurnTestSession.NewClient(Session.Host);
        var account = await AssistantTurnTestSession.PlatformAccountAsync(Session.Host, client);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client, Root + "/notice");
        return (account, client);
    }

    /// <summary>Una organización registrada por una persona, en el estado pedido y con su espacio preparado.</summary>
    internal async Task<Guid> OrganizationAsync(string name, TenantStatus status, DateTime? createdAtUtc = null)
    {
        using var visitor = AssistantTurnTestSession.NewClient(Session.Host);
        var owner = await AccountJourney.RegisterAsync(Session.Host, visitor, Ct);
        var tenant = Tenant.CreateBusiness(name, requiresApproval: status == TenantStatus.PendingApproval);
        using var scope = Session.Host.Services.CreateScope();
        var services = scope.ServiceProvider;
        Assert.True(tenant.RecordRegistration(owner.UserId, TenantRegistrationSource.SelfService,
            createdAtUtc ?? services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime).IsSuccess);
        if (status != TenantStatus.PendingApproval) Assert.True(tenant.Activate().IsSuccess);
        if (status == TenantStatus.Suspended) Assert.True(tenant.Suspend().IsSuccess);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().Tenants.Add(tenant);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return tenant.Id;
    }

    /// <summary>Pide algo en una conversación nueva: el modelo simulado llama a la herramienta con esos argumentos.</summary>
    internal async Task<(JsonElement Message, JsonElement Tool)> AskAsync(HttpClient client, string tool, Dictionary<string, object?> arguments,
        string question = Question)
    {
        var (name, data) = await TurnAsync(client, tool, arguments, question);
        Assert.True(name == "done", data.ToString());
        using var result = JsonDocument.Parse(Session.Provider.ToolResults.Last());
        return (data.GetProperty("message").Clone(), result.RootElement.Clone());
    }

    /// <summary>El código con que se corta un turno que pide una herramienta que no se le ofreció.</summary>
    internal async Task<string?> RefusedAsync(HttpClient client, string tool)
    {
        var (_, data) = await TurnAsync(client, tool, [], Question);
        return data.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    private async Task<(string Event, JsonElement Data)> TurnAsync(HttpClient client, string tool, Dictionary<string, object?> arguments,
        string question)
    {
        var provider = Session.Provider;
        (provider.ToolKey, provider.ToolArguments) = (tool, arguments);
        provider.ToolResults.Clear();
        using var create = AssistantTurnTestSession.Request(HttpMethod.Post, Root + "/conversations", "{}", Guid.NewGuid());
        using var created = await client.SendAsync(create, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var conversation = (await created.Content.ReadFromJsonAsync<AssistantConversationSummaryResponse>(AssistantTurnTestSession.Json, Ct))!;
        using var send = AssistantTurnTestSession.Request(HttpMethod.Post, $"{Root}/conversations/{conversation.Id:D}/messages",
            AssistantTurnTestSession.Body(conversation, question), Guid.NewGuid());
        using var response = await client.SendAsync(send, HttpCompletionOption.ResponseHeadersRead, Ct).WaitAsync(TimeSpan.FromSeconds(30), Ct);
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
        var terminal = await stream.TerminalAsync(Ct);
        return (terminal.Event, terminal.Data.Clone());
    }

    internal Task<(JsonElement Message, JsonElement Tool)> ProposeAsync(HttpClient client, string action, string? target,
        params (string Field, object Value)[] values) => AskAsync(client, AssistantActionTools.ProposeKey, new()
        {
            ["action"] = action,
            ["target"] = target,
            ["values"] = values.Select(value => new { field = value.Field, value = value.Value }).ToArray(),
        });

    /// <summary>La propuesta aceptada, por su ruta.</summary>
    internal async Task<(string Path, JsonElement Proposal)> PreparedAsync(HttpClient client, string action, string? target,
        params (string Field, object Value)[] values)
    {
        var (message, tool) = await ProposeAsync(client, action, target, values);
        Assert.True(message.TryGetProperty("proposal", out var proposal) && proposal.ValueKind == JsonValueKind.Object, tool.ToString());
        var path = $"{Root}/proposals/{proposal.GetProperty("id").GetGuid():D}";
        return (path, await ReadAsync(client, path));
    }

    internal static async Task<JsonElement> ReadAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        using var json = JsonDocument.Parse(body);
        return json.RootElement.Clone();
    }

    /// <summary>El segundo factor de un operador, vencido o recién puesto.</summary>
    internal async Task SetProofAsync(Guid operatorId, bool recent)
    {
        using var scope = Session.Host.Services.CreateScope();
        var nowUtc = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        Assert.NotEqual(0, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<Domain.Authentication.PlatformSession>()
            .Where(row => row.UserId == operatorId)
            .ExecuteUpdateAsync(row => row.SetProperty(item => item.RecentProofUntilUtc, nowUtc.AddMinutes(recent ? 5 : -1)), Ct));
    }

    internal Task GrantAsync(Guid operatorId, IReadOnlyCollection<string> permissions) =>
        PlatformOperators.GrantAsync(Session.Host.Services, operatorId, permissions, Ct);

    internal async Task<T> QueryAsync<T>(Func<ApplicationDbContext, Task<T>> query)
    {
        using var scope = Session.Host.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    /// <summary>Guarda como la pantalla: la ruta de siempre, con la versión que mostró la propuesta.</summary>
    internal static async Task<(HttpStatusCode Status, string? Code)> SaveAsync(HttpClient client, Guid tenantId, string route, uint version, string? reason)
    {
        using var response = await AccountJourney.PostAsync(client, $"/api/platform/tenants/{tenantId:D}/{route}", new { version, reason }, Ct);
        return (response.StatusCode, await CodeAsync(response));
    }

    internal static async Task<string?> CodeAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        if (response.IsSuccessStatusCode || body.Length == 0) return null;
        using var json = JsonDocument.Parse(body);
        return json.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    public ValueTask DisposeAsync() => Session.DisposeAsync();
}
