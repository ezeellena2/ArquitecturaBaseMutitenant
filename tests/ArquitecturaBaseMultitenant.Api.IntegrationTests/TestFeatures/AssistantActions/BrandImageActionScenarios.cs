using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Services.Branding;
using ArquitecturaBaseMultitenant.Domain.Branding;
using SkiaSharp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;

/// <summary>Quitar el logo puesto. La otra organización de la misma persona tiene el suyo, que no se puede nombrar.</summary>
internal sealed class BrandImageActionScenarios : IAssistantActionScenarioSource
{
    private const string Logo = "/api/organization/brand/images/logo";

    public IReadOnlyList<string> Actions { get; } = [OrganizationBrandImageActionSource.ActionKey];

    public async Task<AssistantActionScenario> PrepareAsync(ApiFactory factory, string action, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var client = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, ct);
        var organization = await OrganizationJourney.StageAsync(factory, owner, "Grupo Delta", ct);
        var other = await OrganizationJourney.StageAsync(factory, owner, "Otro logo", ct);
        await AccountJourney.AuthorizeAsync(client, "business", ct, other);
        var foreign = await UploadAsync(client, ct);
        await AccountJourney.AuthorizeAsync(client, "business", ct, organization);
        await UploadAsync(client, ct);
        var label = OrganizationBrandImageActionSource.Label(BrandImageKind.Logo);

        return new(action, owner, client, organization, other,
            RoleActionScenarios.Case(label) with { ShownLabel = label },
            Reject("Ícono"), Reject("Log"), Reject("Sacale el logo a la otra organización"), Reject(foreign.ToString("D")),
            (sender, review, _, token) => sender.DeleteAsync($"{Logo}?version={review.Target!.Version}", token));
    }

    private static AssistantActionScenarioCase Reject(string target) => RoleActionScenarios.Case(target) with { RejectedPath = "target" };

    private static async Task<Guid> UploadAsync(HttpClient client, CancellationToken ct)
    {
        using var bitmap = new SKBitmap(200, 100);
        bitmap.Erase(SKColors.SeaGreen);
        using var image = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        using var form = new MultipartFormDataContent { { new ByteArrayContent(image.ToArray()), "file", "logo.png" }, { new StringContent("0"), "version" } };
        using var response = await client.PutAsync(Logo, form, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("current").GetProperty("key").GetGuid();
    }
}
