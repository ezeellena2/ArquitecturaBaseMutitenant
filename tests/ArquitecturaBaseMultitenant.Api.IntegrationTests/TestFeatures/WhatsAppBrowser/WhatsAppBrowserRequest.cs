using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.WhatsAppBrowser;

/// <summary>Protocolo privado de la fixture, sin controles publicados por la API.</summary>
public sealed record WhatsAppBrowserRequest(string Kind, string Scenario, string Phone, string? Ticket = null,
    Guid? RecoveryId = null, string? Email = null, Guid? MethodId = null, Guid? TenantId = null, string? Text = null,
    WhatsAppBrowserReply? Reply = null, IReadOnlyDictionary<string, JsonElement>? Answers = null, int? FlowIndex = null,
    IReadOnlyDictionary<Guid, IReadOnlyList<string>>? Files = null, string? ReuseScenario = null)
{
    /// <summary>El PhoneNumberId de un número de organización lleva el escenario y no pasa del tope de Meta (60).</summary>
    public const int MaxOrganizationScenario = 40;
    private const int MaxSimulatedFlowIndex = 100;
    private const int MaxSimulatedAnswerText = 1000;
    private const int MaxSimulatedChoiceIdLength = 80;

    public bool IsValid() => Kind is "begin" or "code" or "operatorCode" or "inbound" or "bot" or "events" or "expireTicket" or "recoveryNotice" or "methodEmailCode"
            or "orgNumber" or "orgInbound" or "orgProcess" or "orgOutbound" or "orgDeliver" or "orgFormReply"
            or "orgInboundPhoto" or "orgInboundAudio" or "orgInboundReceipt" or "orgInboundUnknownDocument" or "orgLostFormReply"
        && Scenario is { Length: > 0 and <= 80 } && Scenario.All(value => char.IsAsciiLetterOrDigit(value) || value is '-' or '_')
        && Phone is { Length: 14 } && Phone.StartsWith("+54911345678", StringComparison.Ordinal) && Phone[1..].All(char.IsAsciiDigit)
        && (Kind != "operatorCode" || Phone == WhatsAppBrowserControl.OperatorPhone)
        && (Kind != "recoveryNotice" || RecoveryId is { } recoveryId && recoveryId != Guid.Empty)
        && (Kind != "methodEmailCode" || MethodId is { } methodId && methodId != Guid.Empty
            && (Scenario == "backup-email-1440" && Email == "e8-backup-1440@example.test"
                || Scenario == "backup-email-390" && Email == "e8-backup-390@example.test"))
        && (Kind != "expireTicket" || ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security.ISecureTokenGenerator.HasTokenFormat(Ticket))
        && (Kind is "begin" || !Kind.StartsWith("org", StringComparison.Ordinal) || Scenario.Length <= MaxOrganizationScenario)
        && (Kind == "orgNumber" ? TenantId is { } tenantId && tenantId != Guid.Empty : TenantId is null)
        && (ReuseScenario is null || Kind == "orgNumber" && ReuseScenario != Scenario
            && ReuseScenario.Length is > 0 and <= MaxOrganizationScenario
            && ReuseScenario.All(value => char.IsAsciiLetterOrDigit(value) || value is '-' or '_'))
        && (Kind == "orgInbound" ? (Text is null) != (Reply is null) && (Text is null || IsPlainText(Text)) && (Reply is null || Reply.IsValid())
            : Text is null && Reply is null)
        && (Kind == "orgFormReply"
            ? Answers is { Count: <= WhatsAppFlowLimits.MaxLogicResponseFields }
                && Answers.All(pair => IsFieldKey(pair.Key) && IsAnswerValue(pair.Value))
                && FlowIndex is null or >= 0 and <= MaxSimulatedFlowIndex
                && ValidFiles(Files, Answers)
            : Answers is null && FlowIndex is null && Files is null);

    private static bool ValidFiles(IReadOnlyDictionary<Guid, IReadOnlyList<string>>? files,
        IReadOnlyDictionary<string, JsonElement> answers) =>
        files is null || files.Count <= StructuredAnswerRules.MaxFilesPerResponse
        && files.All(pair => pair.Key != Guid.Empty && pair.Value is { Count: > 0 and <= StructuredAnswerRules.MaxFilesPerResponse }
            && pair.Value.All(RecorridoWhatsAppMediaClient.IsFixture))
        && files.Values.Sum(items => items.Count) <= StructuredAnswerRules.MaxFilesPerResponse
        && !answers.Keys.Any(key => files.ContainsKey(ReadFieldId(key)));

    internal static string NormalizeAnswerKey(string key)
    {
        if (!TryReadAnswerKey(key, out var fieldId, out var row)) throw new ArgumentException("Invalid answer field.", nameof(key));
        var fieldKey = WhatsAppFlowBuilder.FieldKey(fieldId);
        return row is int ordinal ? WhatsAppFlowBuilder.RowWireKey(fieldKey, ordinal) : fieldKey;
    }

    private static Guid ReadFieldId(string key) => TryReadAnswerKey(key, out var id, out _) ? id : Guid.Empty;

    // Texto plano de hasta 200 caracteres: sin controles ni saltos, como lo escribe una persona en una línea.
    private static bool IsPlainText(string text) => text.Length is > 0 and <= 200 && !string.IsNullOrWhiteSpace(text) && !text.Any(char.IsControl);

    private static bool IsFieldKey(string key) => TryReadAnswerKey(key, out _, out _);

    private static bool TryReadAnswerKey(string key, out Guid fieldId, out int? row)
    {
        row = null;
        return Guid.TryParse(key, out fieldId)
            ? fieldId != Guid.Empty
            : WhatsAppFlowBuilder.TryReadWireFieldKey(key, out fieldId, out row);
    }

    private static bool IsAnswerValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => true,
        JsonValueKind.String => value.GetString() is { Length: <= MaxSimulatedAnswerText } text && !text.Contains('\0', StringComparison.Ordinal),
        JsonValueKind.Array => value.GetArrayLength() <= WhatsAppFlowLimits.MaxMultiChoiceOptions
            && value.EnumerateArray().All(item => item.ValueKind == JsonValueKind.String
                && item.GetString() is { Length: > 0 and <= MaxSimulatedChoiceIdLength } choice
                && !choice.Any(char.IsControl)),
        _ => false,
    };

    public override string ToString() => nameof(WhatsAppBrowserRequest);
}

/// <summary>La respuesta que toca la persona: una fila de la lista del menú o un botón que ofreció el bot.</summary>
public sealed record WhatsAppBrowserReply(string Type, string Id)
{
    public bool IsValid() => Type switch
    {
        "list" => BotButtons.ParseOption(Id) is not null || WhatsAppDocumentChoicePayload.TryRead(Id, out _, out _),
        "button" => BotButtons.IsKnown(Id) && BotButtons.ParseOption(Id) is null ||
            WhatsAppAssistantButtonPayload.TryRead(Id, out _, out _),
        _ => false,
    };

    public override string ToString() => nameof(WhatsAppBrowserReply);
}
