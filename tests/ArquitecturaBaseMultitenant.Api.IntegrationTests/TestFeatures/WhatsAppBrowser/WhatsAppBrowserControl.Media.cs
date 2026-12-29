using System.Globalization;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.WhatsAppBrowser;

public sealed partial class WhatsAppBrowserControl
{
    private const int LostFormReplyCode = 131052;

    private void AddFixtureFiles(Dictionary<string, object?> response, OrganizationNumber number,
        IReadOnlyDictionary<Guid, IReadOnlyList<string>> files)
    {
        var media = _services.GetRequiredService<RecorridoWhatsAppMediaClient>();
        foreach (var (fieldId, fixtures) in files)
        {
            response.Add("field_" + fieldId.ToString("N"), fixtures.Select(fixture =>
            {
                var file = media.Stage(number.PhoneNumberId, fixture);
                return new { id = file.Id, file_name = file.FileName, mime_type = file.MimeType, sha256 = file.Sha256 };
            }).ToArray());
        }
    }

    private Task<int> OrganizationInboundMediaAsync(OrganizationNumber number, ScenarioCursor scenario,
        WhatsAppBrowserRequest request, HttpClient client, DateTime nowUtc, CancellationToken ct)
    {
        var (type, fixture) = request.Kind switch
        {
            "orgInboundAudio" => ("audio", "audio"),
            "orgInboundPhoto" when request.Scenario == "foto-ftr-7341" => ("image", "ftrReceipt"),
            "orgInboundPhoto" => ("image", "photo"),
            "orgInboundReceipt" => ("document", "e25Receipt"),
            "orgInboundUnknownDocument" => ("document", "e25Unknown"),
            _ => throw new InvalidOperationException("Unknown synthetic inbound medium."),
        };
        var file = _services.GetRequiredService<RecorridoWhatsAppMediaClient>().Stage(number.PhoneNumberId, fixture);
        var message = new Dictionary<string, object>
        {
            ["from"] = scenario.Phone[1..],
            ["id"] = $"wamid.fixture.{type}." + Guid.NewGuid().ToString("N"),
            ["timestamp"] = MessageTimestamp(nowUtc),
            ["type"] = type,
            [type] = new { id = file.Id, mime_type = file.MimeType, sha256 = file.Sha256, filename = file.FileName },
        };
        return PostOrganizationWebhookAsync(number, message, client, ct);
    }

    private static Task<int> OrganizationLostFormReplyAsync(OrganizationNumber number, ScenarioCursor scenario,
        HttpClient client, DateTime nowUtc, CancellationToken ct)
    {
        var status = new Dictionary<string, object>
        {
            // Un mismo escenario puede repetir el callback para comprobar la idempotencia del aviso.
            ["id"] = "wamid.fixture.lost." + number.ChannelId.ToString("N"),
            ["status"] = "failed",
            ["recipient_id"] = scenario.Phone[1..],
            ["timestamp"] = MessageTimestamp(nowUtc),
            ["errors"] = new[] { new { code = LostFormReplyCode } },
        };
        return PostOrganizationWebhookAsync(number, status, client, ct, collection: "statuses");
    }

    private static string MessageTimestamp(DateTime nowUtc) =>
        new DateTimeOffset(nowUtc).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
}
