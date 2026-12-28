using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Account;

/// <summary>El enlace y el pedido no están disponibles para visitantes ni operadores de Plataforma.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class DataExportTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Route = "/api/me/data-export";

    [Fact]
    public async Task Anonymous_access_cannot_request_or_download()
    {
        using var client = Legal.DataExportTests.CreateClient(factory);
        using var request = await AccountJourney.PostAsync(client, Route, new { confirmedEmail = "anonymous@example.test" }, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, request.StatusCode);
        using var download = await client.GetAsync($"{Route}/{Guid.NewGuid()}/download", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, download.StatusCode);
    }

    [Fact]
    public async Task Operator_cannot_request_or_download_an_export()
    {
        using var client = Legal.DataExportTests.CreateClient(factory);
        var actor = await AccountJourney.RegisterAsync(factory, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, actor.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        using var request = await AccountJourney.PostAsync(client, Route, new { confirmedEmail = actor.Email.Value }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, request.StatusCode);
        using var download = await client.GetAsync($"{Route}/{Guid.NewGuid()}/download", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, download.StatusCode);
    }
}
