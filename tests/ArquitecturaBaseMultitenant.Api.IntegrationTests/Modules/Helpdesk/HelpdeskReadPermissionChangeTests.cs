using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>S1. La lista y la ficha descartan el contenido privado si otra copia retira la lectura antes de entregarlo.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskReadPermissionChangeTests(ApiFactory factory)
{
    private const string Requests = "/api/organization/helpdesk/requests";
    private const string Title = "Asunto reservado";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true, HttpStatusCode.Forbidden)]
    [InlineData(false, HttpStatusCode.NotFound)]
    public async Task Revoking_read_all_during_the_request_withholds_private_content(bool list, HttpStatusCode expected)
    {
        var change = new HelpdeskPermissionChange(factory);
        await change.RunAsync([Permissions.Roles.Read, Permissions.Helpdesk.ReadAll], Permissions.Helpdesk.ReadAll,
            async (owner, _, _) =>
            {
                using var created = await HelpdeskRequestPersistenceTests.SubmitAsync(owner, Guid.NewGuid().ToString("N"), Title);
                Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
                return (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
            },
            async pending =>
            {
                var path = list ? Requests : $"{Requests}/{pending.Data.Request}";
                using var result = await pending.ReadAsync(path);
                Assert.Equal(expected, result.StatusCode);
                var body = await result.Content.ReadAsStringAsync(Ct);
                Assert.DoesNotContain(Title, body);
                Assert.DoesNotContain("Falla de prueba", body);
                Assert.DoesNotContain("totalCount", body);
                if (list) Assert.DoesNotContain(pending.Data.Request.ToString(), body, StringComparison.OrdinalIgnoreCase);
            });
    }
}
