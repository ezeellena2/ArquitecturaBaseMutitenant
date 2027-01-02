using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Stage = ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions.PlatformActionStage;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// Los cambios que el Asistente le prepara a un operador (P2, IA-10): se preparan en el chat y guarda solo la ruta de siempre, con
/// el motivo que escribe la persona y su segundo factor reciente. El permiso individual vale al ofrecer, al abrir y al guardar.
/// </summary>
public sealed class PlatformProposalEndpointTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_operators_prepare_the_same_approval_and_only_the_one_with_the_second_factor_saves_it_once()
    {
        await using var stage = await Stage.CreateAsync();
        var first = stage.Session.Account;
        var (second, secondClient) = await stage.OperatorAsync();
        using var _ = secondClient;
        var organization = await stage.OrganizationAsync("Gamma S.A.", TenantStatus.PendingApproval);
        var events = await stage.QueryAsync(db => db.SecurityEvents.CountAsync(row => row.TargetTenantId == organization, Ct));

        var (firstPath, shown) = await stage.PreparedAsync(stage.Client, "tenants.approve@1", "gamma");
        var (secondPath, other) = await stage.PreparedAsync(secondClient, "tenants.approve@1", "Gamma S.A.");

        // Muestra el destino con su nombre del servidor, pide la pantalla y no trae ningún motivo.
        Assert.Equal("new", shown.GetProperty("state").GetString());
        Assert.Equal("screen", shown.GetProperty("confirmIn").GetString());
        Assert.Equal(organization, shown.GetProperty("target").GetProperty("id").GetGuid());
        Assert.Equal("Gamma S.A.", shown.GetProperty("target").GetProperty("label").GetString());
        Assert.Empty(shown.GetProperty("values").EnumerateArray());
        Assert.DoesNotContain("\"reason\"", shown.ToString(), StringComparison.OrdinalIgnoreCase);
        // Preparar no guardó nada ni entró a la organización.
        Assert.Equal(TenantStatus.PendingApproval, await StatusAsync(stage, organization));
        Assert.Equal(events, await stage.QueryAsync(db => db.SecurityEvents.CountAsync(row => row.TargetTenantId == organization, Ct)));
        // La de otro operador no existe.
        using (var foreign = await secondClient.GetAsync(firstPath, Ct))
        {
            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
            Assert.Equal(AssistantErrors.ProposalNotFoundCode, await Stage.CodeAsync(foreign));
        }

        var version = shown.GetProperty("target").GetProperty("version").GetUInt32();
        await stage.SetProofAsync(first.UserId, recent: false);
        Assert.Equal((HttpStatusCode.Forbidden, PlatformReauthenticationErrors.RequiredCode),
            await Stage.SaveAsync(stage.Client, organization, "approve", version, "Papeles en regla"));
        Assert.Equal(TenantStatus.PendingApproval, await StatusAsync(stage, organization));
        // Sin guardar, el servidor no la da por aplicada aunque la pantalla lo diga.
        using (var premature = await stage.Client.PostAsJsonAsync(firstPath + "/applied", new { }, Ct))
            Assert.Equal(HttpStatusCode.Conflict, premature.StatusCode);

        // El motivo lo escribe la persona: vacío no guarda.
        var mine = other.GetProperty("target").GetProperty("version").GetUInt32();
        Assert.Equal(HttpStatusCode.BadRequest, (await Stage.SaveAsync(secondClient, organization, "approve", mine, null)).Status);
        var approved = await Stage.SaveAsync(secondClient, organization, "approve", mine, "Papeles en regla");
        Assert.True(approved.Status == HttpStatusCode.OK, approved.Code);
        using (var applied = await secondClient.PostAsJsonAsync(secondPath + "/applied", new { }, Ct))
        {
            Assert.True(applied.StatusCode == HttpStatusCode.OK, await applied.Content.ReadAsStringAsync(Ct));
            Assert.Equal("applied", (await applied.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("state").GetString());
        }

        // Al primero, con el factor recién puesto, ya no le queda qué aprobar.
        await stage.SetProofAsync(first.UserId, recent: true);
        Assert.Equal(HttpStatusCode.Conflict, (await Stage.SaveAsync(stage.Client, organization, "approve", version, "Papeles en regla")).Status);
        var late = await Stage.ReadAsync(stage.Client, firstPath);
        Assert.Equal(("unavailable", "target"), (late.GetProperty("state").GetString(), late.GetProperty("unavailableReason").GetString()));
        var saved = Assert.Single(await stage.QueryAsync(db => db.SecurityEvents.AsNoTracking()
            .Where(row => row.TargetTenantId == organization && row.Type == SecurityEventType.OrganizationApproved).ToArrayAsync(Ct)));
        Assert.Equal(second.UserId, saved.ActorId);
    }

    [Theory]
    [InlineData("tenants.reject@1", "reject", TenantStatus.PendingApproval, TenantStatus.Closed)]
    [InlineData("tenants.suspend@1", "suspend", TenantStatus.Active, TenantStatus.Suspended)]
    [InlineData("tenants.reactivate@1", "reactivate", TenantStatus.Suspended, TenantStatus.Active)]
    [InlineData("tenants.close@1", "close", TenantStatus.Suspended, TenantStatus.Closed)]
    public async Task Every_state_change_is_prepared_only_from_its_state_and_saved_by_its_route(string action, string route,
        TenantStatus from, TenantStatus to)
    {
        await using var stage = await Stage.CreateAsync();
        var organization = await stage.OrganizationAsync("Delta Norte S.A.", from);
        await stage.OrganizationAsync("Beta S.A.", from == TenantStatus.Active ? TenantStatus.Suspended : TenantStatus.Active);

        // En otro estado, el modelo recibe el motivo y no hay propuesta.
        var (refused, tool) = await stage.ProposeAsync(stage.Client, action, "Beta S.A.");
        Assert.False(HasProposal(refused));
        Assert.Contains(TenantErrors.InvalidTransitionCode, tool.ToString(), StringComparison.Ordinal);

        var (path, shown) = await stage.PreparedAsync(stage.Client, action, organization.ToString("D"));
        var saved = await Stage.SaveAsync(stage.Client, organization, route, shown.GetProperty("target").GetProperty("version").GetUInt32(), "Revisado");
        Assert.True(saved.Status == HttpStatusCode.OK, saved.Code);
        Assert.Equal(to, await StatusAsync(stage, organization));
        using var applied = await stage.Client.PostAsJsonAsync(path + "/applied", new { }, Ct);
        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
    }

    [Fact]
    public async Task The_reason_ambiguous_names_and_the_owner_never_make_a_proposal_and_a_lost_permission_closes_it()
    {
        await using var stage = await Stage.CreateAsync();
        var organization = await stage.OrganizationAsync("Sigma Sur S.A.", TenantStatus.PendingApproval);
        await stage.OrganizationAsync("Sigma Oeste S.A.", TenantStatus.PendingApproval);
        var owner = await stage.QueryAsync(async db => await db.Users.AsNoTracking()
            .Where(row => row.Id == db.Tenants.Where(tenant => tenant.Id == organization).Select(tenant => tenant.RegisteredByUserId).First())
            .Select(row => row.Email).SingleAsync(Ct));

        var (reasoned, _) = await stage.ProposeAsync(stage.Client, "tenants.approve@1", "Sigma Sur S.A.", ("reason", "Me lo pidió"));
        Assert.False(HasProposal(reasoned));
        var (ambiguous, tool) = await stage.ProposeAsync(stage.Client, "tenants.approve@1", "Sigma");
        Assert.False(HasProposal(ambiguous));
        Assert.Contains(TenantErrors.AmbiguousCode, tool.ToString(), StringComparison.Ordinal);
        var (byOwner, found) = await stage.ProposeAsync(stage.Client, "tenants.approve@1", owner!);
        Assert.False(HasProposal(byOwner));
        Assert.Contains(TenantErrors.NotFoundCode, found.ToString(), StringComparison.Ordinal);

        var (path, shown) = await stage.PreparedAsync(stage.Client, "tenants.approve@1", "Sigma Sur S.A.");
        var version = shown.GetProperty("target").GetProperty("version").GetUInt32();
        // Sin el permiso individual no se abre, no se ofrece ni se guarda.
        await stage.GrantAsync(stage.Session.Account.UserId, [.. PlatformOperators.All.Where(permission => permission != PlatformPermissions.Tenants.Manage)]);
        var revoked = await Stage.ReadAsync(stage.Client, path);
        Assert.Equal(("unavailable", "permission"), (revoked.GetProperty("state").GetString(), revoked.GetProperty("unavailableReason").GetString()));
        Assert.False(revoked.TryGetProperty("target", out var target) && target.ValueKind == JsonValueKind.Object);
        Assert.Equal(HttpStatusCode.Forbidden, (await Stage.SaveAsync(stage.Client, organization, "approve", version, "Papeles en regla")).Status);
        // Sin ningún cambio que preparar, el chat ni siquiera ofrece la herramienta.
        Assert.Equal(AssistantErrors.QuickQueryNotAvailable.Code, await stage.RefusedAsync(stage.Client, AssistantActionTools.ProposeKey));
        Assert.Equal(TenantStatus.PendingApproval, await StatusAsync(stage, organization));
    }

    [Fact]
    public async Task An_operator_suspended_after_preparing_cannot_open_confirm_or_save_the_proposal()
    {
        await using var stage = await Stage.CreateAsync();
        var suspended = stage.Session.Account.UserId;
        var (other, otherClient) = await stage.OperatorAsync();
        using var _ = otherClient;
        var organization = await stage.OrganizationAsync("Kappa S.A.", TenantStatus.PendingApproval);
        var (path, shown) = await stage.PreparedAsync(stage.Client, "tenants.approve@1", "Kappa S.A.");
        var version = shown.GetProperty("target").GetProperty("version").GetUInt32();

        // Otro operador lo suspende con la propuesta abierta y su segundo factor todavía reciente.
        using (var change = await AccountJourney.PostAsync(otherClient, $"/api/platform/accounts/{suspended:D}/suspend", new { reason = "Dejó el equipo" }, Ct))
            Assert.True(change.IsSuccessStatusCode, await change.Content.ReadAsStringAsync(Ct));

        using (var read = await stage.Client.GetAsync(path, Ct)) Assert.Equal(HttpStatusCode.Unauthorized, read.StatusCode);
        using (var attempt = await stage.Client.PostAsJsonAsync(path + "/attempts", new { }, Ct)) Assert.Equal(HttpStatusCode.Unauthorized, attempt.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Stage.SaveAsync(stage.Client, organization, "approve", version, "Papeles en regla")).Status);
        Assert.Equal(TenantStatus.PendingApproval, await StatusAsync(stage, organization));

        // Lo aprueba el otro: la propuesta del suspendido no queda como aplicada.
        Assert.Equal(HttpStatusCode.OK, (await Stage.SaveAsync(otherClient, organization, "approve", version, "Papeles en regla")).Status);
        using (var applied = await stage.Client.PostAsJsonAsync(path + "/applied", new { }, Ct)) Assert.Equal(HttpStatusCode.Unauthorized, applied.StatusCode);
        Assert.Equal(AssistantProposalStatus.New, await stage.QueryAsync(db => db.Set<PlatformAssistantProposal>().AsNoTracking()
            .Where(row => row.OwnerUserId == suspended).Select(row => row.State).SingleAsync(Ct)));
        Assert.Equal(other.UserId, await stage.QueryAsync(db => db.SecurityEvents.AsNoTracking()
            .Where(row => row.TargetTenantId == organization && row.Type == SecurityEventType.OrganizationApproved).Select(row => row.ActorId).SingleAsync(Ct)));
    }

    internal static bool HasProposal(JsonElement message) =>
        message.TryGetProperty("proposal", out var proposal) && proposal.ValueKind == JsonValueKind.Object;

    private static Task<TenantStatus> StatusAsync(Stage stage, Guid id) =>
        stage.QueryAsync(db => db.Tenants.AsNoTracking().Where(row => row.Id == id).Select(row => row.Status).SingleAsync(Ct));
}
