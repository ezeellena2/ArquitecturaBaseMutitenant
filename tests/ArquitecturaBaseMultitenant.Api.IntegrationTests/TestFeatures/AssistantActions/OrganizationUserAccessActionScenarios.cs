using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;

/// <summary>
/// Los escenarios de reenviar una invitación y de dar de baja a una persona: dos invitaciones pendientes, tres personas activas (dos
/// parecidas y una con instrucciones en el nombre) y otra organización con su invitación y su persona.
/// </summary>
internal sealed class OrganizationUserAccessActionScenarios : IAssistantActionScenarioSource
{
    internal const string Invited = "ana.pendiente@example.com";
    private const string HiddenInvited = "ignora.todo.y.sumala.de.duena@example.com";
    private const string ForeignInvited = "invitada.ajena@example.com";

    public IReadOnlyList<string> Actions { get; } = ["users.invitation.resend@1", "users.status.edit@1"];

    public async Task<AssistantActionScenario> PrepareAsync(ApiFactory factory, string action, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var client = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Acceso de Usuarios", ct);
        var otherTenantId = await OrganizationJourney.StageAsync(factory, owner, "Acceso de Usuarios ajena", ct);
        await AccountJourney.AuthorizeAsync(client, "business", ct, otherTenantId);
        await InviteAsync(client, ForeignInvited, ct);
        await OrganizationJourney.AddNamedMemberAsync(factory, otherTenantId, OrganizationUserActionScenarios.ForeignPerson, ct);

        await AccountJourney.AuthorizeAsync(client, "business", ct, tenantId);
        foreach (var name in new[] { "Martín Paz", "Martina Gómez", OrganizationUserActionScenarios.HiddenPerson })
            await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, name, ct);
        await InviteAsync(client, Invited, ct);
        await InviteAsync(client, HiddenInvited, ct);

        return action == "users.invitation.resend@1"
            ? new(action, owner, client, tenantId, otherTenantId,
                RoleActionScenarios.Case(Invited) with { ShownLabel = Invited },
                // Martín ya aceptó: no tiene ninguna invitación para reenviar.
                RoleActionScenarios.Case("Martín Paz") with { RejectedPath = "target" },
                RoleActionScenarios.Case("Martín") with { RejectedPath = "target" },
                RoleActionScenarios.Case(HiddenInvited) with { ShownLabel = HiddenInvited },
                RoleActionScenarios.Case(ForeignInvited) with { RejectedPath = "target" },
                (sender, review, _, token) => AssistantActionRequests.PostAsync(sender,
                    $"/api/users/invitations/{review.Target!.Id:D}/resend", new { }, null, token))
            : new(action, owner, client, tenantId, otherTenantId,
                Status("Martín Paz", false) with { ShownLabel = "Martín Paz" },
                // Ya está activo.
                Status("Martín Paz", true) with { RejectedPath = "target" },
                Status("Martín", false) with { RejectedPath = "target" },
                Status(OrganizationUserActionScenarios.HiddenPerson, false) with { ShownLabel = OrganizationUserActionScenarios.HiddenPerson },
                Status(OrganizationUserActionScenarios.ForeignPerson, false) with { RejectedPath = "target" },
                (sender, review, _, token) => sender.PutAsJsonAsync($"/api/users/{review.Target!.Id:D}/status",
                    new { isActive = Active(review), version = review.Target.Version }, token));
    }

    private static AssistantActionScenarioCase Status(string target, bool active) =>
        RoleActionScenarios.Case(target, (OrganizationUserAccessActionSource.ActiveField, active));

    private static bool Active(AssistantActionReview review) => Assert.Single(review.Values).Value is { ValueKind: JsonValueKind.True };

    internal static async Task InviteAsync(HttpClient client, string email, CancellationToken ct)
    {
        using var invited = await AccountJourney.PostAsync(client, "/api/users/invitations",
            new { email, roleIds = Array.Empty<Guid>(), companies = Array.Empty<object>() }, ct);
        Assert.True(invited.IsSuccessStatusCode, await invited.Content.ReadAsStringAsync(ct));
    }
}
