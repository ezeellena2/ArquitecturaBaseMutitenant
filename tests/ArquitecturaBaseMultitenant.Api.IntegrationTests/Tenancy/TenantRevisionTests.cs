using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Notifications;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>
/// Lo que queda abierto cuando se mueven los datos de una organización (E10-H, K1): una pantalla y una conexión de avisos de antes
/// no siguen, y volver a entrar alcanza para trabajar de nuevo.
/// </summary>
[Collection(SimulatedAvailabilityGroup.Name)]
public sealed class TenantRevisionTests(SimulatedAvailabilityHost api)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_screen_from_before_cannot_save_even_if_the_version_matches_until_the_person_enters_again()
    {
        var owner = await api.OwnerAsync("Mudada SRL", Ct);
        Assert.Null(owner.Session.TenantRevision);
        using var created = await AccountJourney.PostAsync(owner.Client, "/api/roles", RoleBody("Nombre de antes", null), Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var path = $"/api/roles/{await created.Content.ReadFromJsonAsync<Guid>(Ct):D}";
        var version = (await owner.Client.GetFromJsonAsync<JsonNode>(path, Ct))!["version"]!.GetValue<uint>();
        api.Availability.Set(owner.TenantId, TenantAvailabilityState.Maintenance);
        api.Availability.Reopen(owner.TenantId);

        // Acá no se mudó nada de verdad, así que la versión que leyó la pantalla sigue siendo la que está guardada.
        await AssertReloadRequiredAsync(await SaveAsync(owner.Session));
        var renewed = await owner.Session.RenewAsync(api.Factory, Ct);
        Assert.Null(renewed.TenantRevision);
        await AssertReloadRequiredAsync(await SaveAsync(renewed));

        var again = await api.EnterAsync(owner.Browser, "business", owner.TenantId, Ct);
        Assert.Equal("1", again.TenantRevision);
        var untouched = (await again.Client.GetFromJsonAsync<JsonNode>(path, Ct))!;
        Assert.Equal(("Nombre de antes", version), (untouched["name"]!.GetValue<string>(), untouched["version"]!.GetValue<uint>()));
        using var saved = await SaveAsync(again);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        var kept = await again.RenewAsync(api.Factory, Ct);
        Assert.Equal("1", kept.TenantRevision);
        Assert.Equal("Nombre nuevo", (await kept.Client.GetFromJsonAsync<JsonNode>(path, Ct))!["name"]!.GetValue<string>());

        Task<HttpResponseMessage> SaveAsync(EnteredSession session) =>
            session.Client.PutAsJsonAsync(path, RoleBody("Nombre nuevo", version), Ct);
    }

    [Fact]
    public async Task An_open_notice_stream_closes_when_its_organization_pauses_or_moves_and_the_others_go_on()
    {
        var owner = await api.OwnerAsync("Pausada SRL", Ct);
        var movedId = await OrganizationJourney.StageAsync(api.Factory, owner.Account, "Mudada SRL", Ct);
        var moved = await api.EnterAsync(owner.Browser, "business", movedId, Ct);
        var personal = await api.EnterAsync(owner.Browser, "consumer", null, Ct);
        using var pausedStream = await LiveNoticesMultiCopyTests.OpenAsync(owner.Client);
        using var pausedNotices = await LiveNoticesMultiCopyTests.ReaderAsync(pausedStream);
        using var movedStream = await LiveNoticesMultiCopyTests.OpenAsync(moved.Client);
        using var movedNotices = await LiveNoticesMultiCopyTests.ReaderAsync(movedStream);
        using var personalStream = await LiveNoticesMultiCopyTests.OpenAsync(personal.Client);
        using var personalNotices = await LiveNoticesMultiCopyTests.ReaderAsync(personalStream);

        api.Availability.Set(owner.TenantId, TenantAvailabilityState.Maintenance);
        await PublishAsync(owner.Account.UserId);
        Assert.Null(await LiveNoticesMultiCopyTests.LineAsync(pausedNotices));
        await AssertNoticeAsync(movedNotices);
        await AssertNoticeAsync(personalNotices);
        await AssertCannotConnectAsync(owner.Client, TenantErrors.MaintenanceCode);

        // Se mudó y ya volvió: nadie la vio en pausa, pero esa conexión también es de antes.
        api.Availability.Reopen(movedId);
        await PublishAsync(owner.Account.UserId);
        Assert.Null(await LiveNoticesMultiCopyTests.LineAsync(movedNotices));
        await AssertNoticeAsync(personalNotices);
        await AssertCannotConnectAsync(moved.Client, TenantErrors.ReloadRequiredCode);
    }

    private static object RoleBody(string name, uint? version) => new
    {
        name,
        description = (string?)null,
        scope = nameof(RoleScope.Organization),
        companyId = (Guid?)null,
        permissions = new[] { Permissions.Roles.Read },
        version,
    };

    private static async Task AssertReloadRequiredAsync(HttpResponseMessage response)
    {
        using (response) await AssertCodeAsync(response, TenantErrors.ReloadRequiredCode);
    }

    private static async Task AssertCannotConnectAsync(HttpClient client, string code)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/live-notices");
        request.Headers.Accept.ParseAdd("text/event-stream");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Ct);
        await AssertCodeAsync(response, code);
    }

    private static async Task AssertCodeAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonObject>(Ct))!["code"]!.GetValue<string>());
    }

    private static async Task AssertNoticeAsync(StreamReader notices)
    {
        Assert.Equal("event: notice", await LiveNoticesMultiCopyTests.LineAsync(notices));
        (await LiveNoticesMultiCopyTests.DataAsync(notices)).Dispose();
    }

    /// <summary>Un aviso de la cuenta, que llega a todas sus conexiones: cada una se vuelve a autorizar antes de entregarlo.</summary>
    private async Task PublishAsync(Guid userId)
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ILiveNoticeOutbox>().Add(LiveNoticeAddress.User(userId),
                new LiveNotice(LiveNoticeKind.Account, Guid.CreateVersion7()));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }
}
