using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// KAN-60 en una ruta real: el reintento de la importación de contactos con otro boundary y otro orden de las partes
/// (como lo arma de nuevo el navegador) devuelve la respuesta de la primera, sin importar otra vez; otro archivo con la
/// misma clave da 422.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppContactImportIdempotencyTests(ApiFactory factory)
{
    private const string Import = "/api/organization/whatsapp/contacts/import";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Import_retried_with_another_boundary_and_part_order_replays_the_first_import_and_rejects_another_file()
    {
        await using var host = WhatsAppAttentionJourney.Host(factory, new FakeGraph());
        using var client = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, client, Ct);
        var csv = Encoding.UTF8.GetBytes($"Teléfono;Etiqueta\n{WhatsAppAttentionJourney.NewPhone()};VIP");
        var key = Guid.NewGuid();

        using var first = await ImportAsync(client, "intento-uno", csv, tagFirst: false, key);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstBody = await first.Content.ReadAsStringAsync(Ct);
        using (var parsed = JsonDocument.Parse(firstBody))
            Assert.Equal((1, 0), (parsed.RootElement.GetProperty("imported").GetInt32(), parsed.RootElement.GetProperty("updated").GetInt32()));

        using var retried = await ImportAsync(client, "intento-dos", csv, tagFirst: true, key);
        Assert.Equal(HttpStatusCode.OK, retried.StatusCode);
        Assert.Equal("true", retried.Headers.GetValues("Idempotent-Replayed").Single());
        // Importado otra vez, el contacto ya existía: diría 0 nuevos y 1 actualizado.
        Assert.Equal(firstBody, await retried.Content.ReadAsStringAsync(Ct));

        var otherFile = Encoding.UTF8.GetBytes($"Teléfono;Etiqueta\n{WhatsAppAttentionJourney.NewPhone()};VIP");
        using var reused = await ImportAsync(client, "intento-tres", otherFile, tagFirst: false, key);
        Assert.Equal((HttpStatusCode)422, reused.StatusCode);
        Assert.Equal("Request.IdempotencyKeyReused",
            (await WhatsAppAttentionJourney.JsonAsync(reused, Ct)).GetProperty("code").GetString());
    }

    private static Task<HttpResponseMessage> ImportAsync(HttpClient client, string boundary, byte[] csv, bool tagFirst, Guid key)
    {
        var content = new MultipartFormDataContent(boundary);
        var file = new ByteArrayContent(csv);
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        var tag = new StringContent("Feria", Encoding.UTF8);
        if (tagFirst)
        {
            content.Add(tag, "tag");
            content.Add(file, "file", "contactos.csv");
        }
        else
        {
            content.Add(file, "file", "contactos.csv");
            content.Add(tag, "tag");
        }

        var request = new HttpRequestMessage(HttpMethod.Post, Import) { Content = content };
        request.Headers.Add("Idempotency-Key", key.ToString("D"));
        return client.SendAsync(request, Ct);
    }
}
