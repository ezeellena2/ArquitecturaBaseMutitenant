using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk;

/// <summary>Ejemplifica el mismo pedido en los distintos accesos, con datos ficticios y los modelos publicados.</summary>
internal static class HelpdeskContractExamples
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(), new Json.MoneyJsonConverter() },
    };

    private static readonly DateTime CreatedAtUtc = new(2026, 12, 28, 13, 15, 0, DateTimeKind.Utc);
    private static readonly HelpdeskRequestListItemResponse Own = new(
        Guid.Parse("11000000-0000-4000-8000-000000000001"), null, HelpdeskRequestType.Problem,
        "No puedo guardar el formulario", HelpdeskRequestStatus.Received, CreatedAtUtc, CreatedAtUtc, true, null);
    private static readonly HelpdeskRequestListItemResponse WithAuthor = Own with { RequestedBy = "Ana Ejemplo" };

    public static HelpdeskLimitsResponse Limits => new(10, 5, 5, ["image/png", "image/jpeg"], true);
    public static HelpdeskVideoGrantResponse Video => new(Guid.Parse("11000000-0000-4000-8000-000000000008"),
        CreatedAtUtc.Add(HelpdeskVideoGrant.Lifetime), false);
    public static HelpdeskSimilarResponse Similar => new([
        new(Guid.Parse("11000000-0000-4000-8000-000000000006"), null, "Falla al guardar", HelpdeskRequestStatus.InProgress)]);
    public static HelpdeskCreatedResponse Created => new(Own.Id, Own.Title, Own.Status);
    public static HelpdeskRequestPageResponse OwnPage => new([Own], null, false, 1, false);
    public static HelpdeskRequestPageResponse AllPage => new([WithAuthor], null, false, 1, false);
    public static HelpdeskRequestDetailResponse Detail => new(Own,
        "Al guardar vuelvo a la lista sin ver mi respuesta.", HelpdeskRequestOrigin.Web, "Formularios",
        [new HelpdeskCaptureResponse(Guid.Parse("11000000-0000-4000-8000-000000000002"), 0)],
        new HelpdeskRequestCapabilities(true));
    public static PlatformHelpdeskRequestDetailResponse PlatformDetail => new(WithAuthor, Detail.Description,
        Detail.Origin, Detail.Screen, Detail.Captures, Detail.Can, "Organización de ejemplo", HelpdeskDeliveryState.Pending, null);
    public static PlatformHelpdeskPageResponse Inbox => new(new([new PlatformHelpdeskRequestResponse(
        Own.Id, Guid.Parse("11000000-0000-4000-8000-000000000003"), "Organización de ejemplo", Own.Title,
        Own.Type, Own.Status, Own.Number, CreatedAtUtc, Own.IsPrivate, HelpdeskDeliveryState.Pending, null)], null, false, 1, false), 1, 1, false, false);

    private static readonly PlatformHelpdeskIncidentResponse Incident = new(
        Guid.Parse("11000000-0000-4000-8000-000000000007"), Guid.Parse("11000000-0000-4000-8000-000000000003"),
        "Organización de ejemplo", "S-11000000000040008000000000000007", CreatedAtUtc, HelpdeskRequestStatus.Received, 3);
    public static HelpdeskFailureSummary IncidentSummary => new(Incident.Reference, Incident.OccurredAtUtc, Incident.Status);
    public static PlatformHelpdeskIncidentsResponse Incidents => new([Incident], null, false);
    public static PlatformHelpdeskIncidentDetailResponse IncidentDetail => new(Incident,
        new HelpdeskFailureDiagnosis("Example.Service", 103, "System.InvalidOperationException"));

    public static HelpdeskMessageResponse Reply => new(Guid.Parse("11000000-0000-4000-8000-000000000004"),
        null, false, "Pude volver a entrar.", CreatedAtUtc, null, HelpdeskDeliveryState.Pending);
    public static HelpdeskMessagePageResponse Messages => new([Reply], null, false, null, null);
    public static HelpdeskNoticePreferencesResponse NoticePreferences => new(true, true, true, 3, true, true, true, false, null, null);
    public static HelpdeskNoticePreferencesResponse UpdatedNoticePreferences => NoticePreferences with { Reply = false, Version = 4 };

    public static IReadOnlyDictionary<string, JsonNode>? ConversationBody(string path)
    {
        object? body = path.Split('/')[^1] switch
        {
            "search" => new HelpdeskSimilarHttpRequest("guardar"),
            "videos" => new HelpdeskVideoHttpRequest(2048, "video/mp4"),
            "joins" => new HelpdeskJoinHttpRequest(Reply.Text, 5),
            "replies" => new HelpdeskReplyHttpRequest(Reply.Text),
            "confirmation" => new HelpdeskConfirmationHttpRequest(false, Guid.Parse("11000000-0000-4000-8000-000000000005"),
                "Todavía no se guarda."),
            "seen" => new HelpdeskSeenHttpRequest(1, "comprobante-de-ejemplo"),
            "notice-preferences" => new UpdateHelpdeskNoticePreferencesHttpRequest(false, true, true, NoticePreferences.Version),
            "mute" => new MuteHelpdeskHttpRequest(null, 2),
            _ => null,
        };
        return body is null ? null : new Dictionary<string, JsonNode> { ["s2"] = JsonSerializer.SerializeToNode(body, Options)! };
    }

    public static HelpdeskInterventionResponse Intervention => new("Link", 8,
        [new("SOP-284", CreatedAtUtc), new("SOP-285", CreatedAtUtc.AddMinutes(2))]);

    public static IReadOnlyDictionary<string, JsonNode> InterventionBody => new Dictionary<string, JsonNode>
    {
        ["elegir"] = JsonSerializer.SerializeToNode(new HelpdeskInterventionHttpRequest("Link", 8, "SOP-285",
            "Verifiqué el pedido correcto."), Options)!,
        ["reanudar"] = JsonSerializer.SerializeToNode(new HelpdeskInterventionHttpRequest("Resume", 9, null,
            "Recuperamos el acceso al proyecto."), Options)!,
    };

    public static HelpdeskSettingsResponse Settings => new(10, 5, 5, 90, 365, 7)
    {
        ClassificationCurrency = HelpdeskTexts.Get("Classification.BillingCurrency", System.Globalization.CultureInfo.InvariantCulture),
    };
    public static HelpdeskSettingsResponse UpdatedSettings => Settings with
    {
        MaxCaptures = 4,
        Version = 8,
        DailyClassificationBudget = new Money(0m, CurrencyCode.Create(Settings.ClassificationCurrency!).Value),
        MonthlyClassificationBudget = new Money(0m, CurrencyCode.Create(Settings.ClassificationCurrency!).Value),
    };

    public static IReadOnlyDictionary<string, JsonNode> Update => new Dictionary<string, JsonNode>
    {
        ["s1"] = JsonSerializer.SerializeToNode(new UpdateHelpdeskSettingsHttpRequest(UpdatedSettings.RequestsPerHour,
            UpdatedSettings.MaxCaptures, UpdatedSettings.MaxCaptureMegabytes, UpdatedSettings.ClosedRetentionDays,
            UpdatedSettings.InactiveRetentionDays, Settings.Version, "Reducir la cantidad de capturas por pedido.",
            UpdatedSettings.ConfirmationDays, UpdatedSettings.DailyIncidentLimit,
            UpdatedSettings.VideoMaxBytes, UpdatedSettings.VideoMaxDurationSeconds, UpdatedSettings.VideoGrantsPerHour,
            UpdatedSettings.DailyClassificationBudget, UpdatedSettings.MonthlyClassificationBudget), Options)!,
    };

    public static IDictionary<string, IOpenApiExample> Create => new Dictionary<string, IOpenApiExample>
    {
        ["sinCapturas"] = new OpenApiExample
        {
            Value = new JsonObject
            {
                ["type"] = nameof(HelpdeskRequestType.Problem),
                ["title"] = Own.Title,
                ["description"] = Detail.Description,
                ["visibility"] = nameof(HelpdeskVisibility.Private),
                ["screen"] = Detail.Screen,
            },
        },
    };

    public static IReadOnlyDictionary<string, JsonNode> Jira => new Dictionary<string, JsonNode>
    {
        ["cambio"] = JsonNode.Parse("""
            {"webhookEvent":"jira:issue_updated","timestamp":1798545600000,
             "issue":{"id":"10001","key":"SOP-284","self":"https://soporte.example.test/rest/api/2/issue/10001",
             "fields":{"project":{"key":"SOP"},"labels":["cliente-prueba",
             "org-11111111111111111111111111111111","pedido-22222222222222222222222222222222"]}}}
            """)!,
    };

    public static string Json(object example) => JsonSerializer.Serialize(example, Options);
}
