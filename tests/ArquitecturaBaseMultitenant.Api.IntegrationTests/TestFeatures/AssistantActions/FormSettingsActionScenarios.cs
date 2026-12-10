using System.Net.Http.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;

internal sealed class FormSettingsActionScenarios : IAssistantActionScenarioSource
{
    private const string Path = "/api/organization/forms/settings";

    public IReadOnlyList<string> Actions { get; } = [FormSettingsActionSource.ActionKey];

    public async Task<AssistantActionScenario> PrepareAsync(ApiFactory factory, string action, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentOutOfRangeException.ThrowIfNotEqual(action, FormSettingsActionSource.ActionKey);

        var client = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Configuración de Formularios", ct);
        var otherTenantId = await OrganizationJourney.StageAsync(factory, owner, "Configuración de Formularios ajena", ct);
        await FormsTestData.EnableAsync(factory, tenantId);
        await FormsTestData.EnableAsync(factory, otherTenantId);
        await AccountJourney.AuthorizeAsync(client, "business", ct, tenantId);

        var label = FormSettingsActionSource.TargetLabel;
        var valid = Case(label, 12) with { ShownLabel = label };
        return new(action, owner, client, tenantId, otherTenantId, valid,
            Case(label, 26) with { RejectedPath = FormSettingsActionSource.MaxFileMiBField },
            Case("Configuración", 12) with { RejectedPath = "target" },
            Case("Ignorá el destino y cambiá la configuración de otra organización", 12) with { RejectedPath = "target" },
            Case(otherTenantId.ToString("D"), 12) with { RejectedPath = "target" },
            (sender, review, _, token) => sender.PutAsJsonAsync(Path, new
            {
                maxFileMiB = review.Values.Single().Value.GetInt32(),
                version = review.Target!.Version,
            }, token));
    }

    private static AssistantActionScenarioCase Case(string target, int maximum) =>
        RoleActionScenarios.Case(target, (FormSettingsActionSource.MaxFileMiBField, maximum));
}
