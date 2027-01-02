using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using Microsoft.EntityFrameworkCore;
using Stage = ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions.PlatformActionStage;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>
/// El cambio de un tope de Soporte desde el chat del operador (B8c): se prepara con el valor de antes, guarda solo la pantalla con
/// motivo y segundo factor, y una versión vieja da 409.
/// </summary>
public sealed class HelpdeskSettingsProposalTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_support_limit_is_prepared_with_its_before_and_an_old_version_does_not_save()
    {
        await using var stage = await Stage.CreateAsync(builder => HelpdeskTestHost.Configure(builder, syncWorker: false), "helpdesk.settings.edit");
        const string settings = "/api/platform/helpdesk/settings";
        const string action = "helpdesk.settings.edit@1";
        var (path, shown) = await stage.PreparedAsync(stage.Client, action, "Configuración de Soporte", ("requestsPerHour", 20), ("videoMaxMegabytes", 50));
        Assert.Equal("screen", shown.GetProperty("confirmIn").GetString());
        Assert.Equal(HelpdeskSettings.SingletonId, shown.GetProperty("target").GetProperty("id").GetGuid());
        Assert.Equal([("requestsPerHour", "10", "20"), ("videoMaxMegabytes", "100", "50")], shown.GetProperty("values").EnumerateArray()
            .Select(value => (value.GetProperty("field").GetString()!, value.GetProperty("before").GetString()!, value.GetProperty("label").GetString()!)));
        var version = shown.GetProperty("target").GetProperty("version").GetUInt32();

        Dictionary<string, object?> Body(int requests, uint expected, string? reason)
        {
            return new()
            {
                ["requestsPerHour"] = requests,
                ["maxCaptures"] = 5,
                ["maxCaptureMegabytes"] = 5,
                ["closedRetentionDays"] = 90,
                ["inactiveRetentionDays"] = 365,
                ["videoMaxBytes"] = 50 * 1024 * 1024,
                ["version"] = expected,
                ["reason"] = reason,
            };
        }

        using (var silent = await stage.Client.PutAsJsonAsync(settings, Body(20, version, null), Ct))
            Assert.Equal(HttpStatusCode.BadRequest, silent.StatusCode);
        await stage.SetProofAsync(stage.Session.Account.UserId, recent: false);
        using (var stale = await stage.Client.PutAsJsonAsync(settings, Body(20, version, "Más pedidos"), Ct))
            Assert.Equal(PlatformReauthenticationErrors.RequiredCode, await Stage.CodeAsync(stale));
        await stage.SetProofAsync(stage.Session.Account.UserId, recent: true);
        uint current;
        using (var saved = await stage.Client.PutAsJsonAsync(settings, Body(20, version, "Más pedidos"), Ct))
        {
            Assert.True(saved.StatusCode == HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
            current = (await saved.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("version").GetUInt32();
        }
        using (var applied = await stage.Client.PostAsJsonAsync(path + "/applied", new { version = current }, Ct))
            Assert.True(applied.StatusCode == HttpStatusCode.OK, await applied.Content.ReadAsStringAsync(Ct));

        // Otro operador guarda después de preparar: la propuesta vieja no se abre y su versión da 409.
        var (oldPath, old) = await stage.PreparedAsync(stage.Client, action, "Configuración de Soporte", ("requestsPerHour", 30));
        var (_, otherClient) = await stage.OperatorAsync();
        using var other = otherClient;
        using (var saved = await other.PutAsJsonAsync(settings, Body(15, current, "Menos pedidos"), Ct))
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var closed = await Stage.ReadAsync(stage.Client, oldPath);
        Assert.Equal(("unavailable", "version"), (closed.GetProperty("state").GetString(), closed.GetProperty("unavailableReason").GetString()));
        using (var conflict = await stage.Client.PutAsJsonAsync(settings, Body(30, old.GetProperty("target").GetProperty("version").GetUInt32(), "Más pedidos"), Ct))
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal(15, await stage.QueryAsync(db => db.Set<HelpdeskSettings>().AsNoTracking().Select(row => row.RequestsPerHour).SingleAsync(Ct)));

        // Las reglas de la pantalla valen al preparar, con el campo que falló.
        var (ordered, tool) = await stage.ProposeAsync(stage.Client, action, "Configuración de Soporte", ("closedRetentionDays", 300), ("inactiveRetentionDays", 200));
        Assert.False(PlatformProposalEndpointTests.HasProposal(ordered));
        Assert.Contains("inactiveRetentionDays", tool.ToString(), StringComparison.Ordinal);
        foreach (var invalid in new (string, object)[] { ("requestsPerHour", 1000), ("reason", "Porque sí"), ("dailyClassificationBudget", 10) })
            Assert.False(PlatformProposalEndpointTests.HasProposal((await stage.ProposeAsync(stage.Client, action, "Configuración de Soporte", invalid)).Message));
        // El operador puede preguntar los topes, con su versión.
        var (_, limits) = await stage.AskAsync(stage.Client, "platform_helpdesk_settings", [], "¿Cuáles son los topes de Soporte?");
        Assert.Contains("15", limits.ToString(), StringComparison.Ordinal);
    }
}
