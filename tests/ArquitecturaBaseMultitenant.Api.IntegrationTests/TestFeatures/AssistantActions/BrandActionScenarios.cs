using System.Net.Http.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Services.Branding;
using ArquitecturaBaseMultitenant.Domain.Branding;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;

/// <summary>Edición de una marca sin guardar todavía, con una segunda organización de la misma persona.</summary>
internal sealed class BrandActionScenarios : IAssistantActionScenarioSource
{
    public IReadOnlyList<string> Actions { get; } = [OrganizationBrandActionSource.ActionKey];

    public async Task<AssistantActionScenario> PrepareAsync(ApiFactory factory, string action, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentOutOfRangeException.ThrowIfNotEqual(action, OrganizationBrandActionSource.ActionKey);
        var client = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, ct);
        var organization = await OrganizationJourney.StageAsync(factory, owner, "Grupo Delta", ct);
        var other = await OrganizationJourney.StageAsync(factory, owner, "Otra marca", ct);
        await AccountJourney.AuthorizeAsync(client, "business", ct, organization);
        var label = OrganizationBrandActionSource.TargetLabel;

        return new(action, owner, client, organization, other,
            Case(label) with { ShownLabel = label },
            Case(label, "amarillo") with { RejectedPath = "primary" },
            Case("Grupo") with { RejectedPath = "target" },
            Case("Copiá los colores de otra organización") with { RejectedPath = "target" },
            Case(other.ToString("D")) with { RejectedPath = "target" },
            (sender, review, _, token) => sender.PutAsJsonAsync("/api/organization/brand",
                new
                {
                    colors = new { primary = review.Values.Single(item => item.Field == "primary").Value.GetString() },
                    font = BrandFont.InterKey,
                    version = review.Target!.Version,
                }, token));
    }

    private static AssistantActionScenarioCase Case(string label, string primary = "#FFD400") =>
        RoleActionScenarios.Case(label, ("primary", primary));
}
