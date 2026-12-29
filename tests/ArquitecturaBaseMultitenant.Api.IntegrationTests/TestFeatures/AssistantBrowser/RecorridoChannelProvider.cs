using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantBrowser;

/// <summary>Autoresponde a escenarios sintéticos sobre los trabajos reales de canal, únicamente en el host Testing.</summary>
internal sealed class RecorridoChannelProvider : IAssistantChannelProvider, IAssistantChannelAuthoringProvider
{
    internal const string ModelId = "claude-haiku-5-5";
    private static readonly AssistantCallUsage Usage = new(10, 2, 0, 0, 0, 0, 0, true);

    public RecorridoChannelProvider(IHostEnvironment environment)
    {
        if (!environment.IsEnvironment("Testing"))
            throw new InvalidOperationException("The channel fixture requires Testing.");
    }

    public bool Fits(AssistantChatBinding binding, IReadOnlyList<ChatMessage> messages) => true;

    public Task<Result<IChatClient>> OpenAsync(AssistantChatBinding binding, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result.Success<IChatClient>(new StubClient()));
    }

    public Task<AssistantChannelProviderResponse> InvokeAsync(IChatClient client, IReadOnlyList<ChatMessage> messages, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var formatted = messages.Single(message => message.Role == ChatRole.System).Text?.Contains("propose_rule", StringComparison.Ordinal) == true
            ? """{"rule":{"event":"Received","conditions":[],"actions":[{"kind":"BuildPdf"}]}}"""
            : ReplyTo(messages.Single(message => message.Role == ChatRole.User).Text
                ?? throw new InvalidOperationException("The channel fixture did not receive a turn."));
        return Task.FromResult(formatted is null
            ? new AssistantChannelProviderResponse(null, null, AssistantErrors.ProviderUnavailableCode)
            : new AssistantChannelProviderResponse(formatted, Usage, null));
    }

    public bool Fits(AssistantChatBinding binding, IReadOnlyList<ChatMessage> messages, IReadOnlyList<AITool> tools) => Fits(binding, messages);

    public Task<Result<IChatClient>> OpenAuthoringAsync(AssistantChatBinding binding, CancellationToken ct) => OpenAsync(binding, ct);

    public Task<AssistantChannelAuthoringProviderResponse> InvokeAuthoringAsync(IChatClient client, IReadOnlyList<ChatMessage> messages,
        IReadOnlyList<AITool> tools, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var input = messages.SingleOrDefault(message => message.Role == ChatRole.User)?.Text;
        var reply = input?.Contains("E25 Documento sin clasificar", StringComparison.Ordinal) == true
            ? """
              {"form":{"name":"Acta sin formato E25","prefix":"ACTE","audience":"Employees","submitLabel":"Registrar",
              "questions":[{"clientFieldId":"10000000-0000-4000-8000-000000000001","label":"Asunto del acta","type":"ShortText","required":true}],
              "titles":[],"reading":{"recognition":"Acta sin formato","writtenByAi":true,
              "fields":[{"fieldId":"10000000-0000-4000-8000-000000000001","data":"Asunto al comienzo del acta","validations":[]}],
              "duplicateFieldIds":[],"attachmentFieldId":null}},"similarTemplateId":null,
              "samples":[{"fieldId":"10000000-0000-4000-8000-000000000001","text":"Actas sin formato"}]}
              """
            : "Sin propuesta para este pedido.";
        return Task.FromResult(new AssistantChannelAuthoringProviderResponse([], reply, Usage, null));
    }

    internal static string? ReplyTo(string prompt)
    {
        var end = prompt.IndexOf('\n');
        using var json = JsonDocument.Parse(end >= 0 ? prompt[..end] : prompt);
        var turn = json.RootElement;
        var history = turn.GetProperty("messages").EnumerateArray()
            .Select(item => (Incoming: item.GetProperty("isIncoming").GetBoolean(), Text: item.GetProperty("text").GetString() ?? string.Empty))
            .ToArray();
        var incoming = history.Where(item => item.Incoming).Select(item => item.Text).ToArray();
        var last = incoming.Last();
        // T23. La falla se simula en la llamada. El tope mensual se prueba antes, en la admisión del turno.
        if (last == "T23:falla. ¿Cuánto cuesta el envío a Salta?") return null;
        if (last.StartsWith("E23:desconocido", StringComparison.Ordinal) || last == "¿Cuánto cuesta el envío a Salta?")
            return Answers(null);
        if (last == "¿Abren el sábado?") return Answers(SaturdayHours(turn));
        if (last == "¿Abren el sábado? ¿Cuánto vendimos?") return Answers(SaturdayHours(turn), includeSales: true);
        var e24 = new E24Turn(incoming, [.. history.Where(item => !item.Incoming).Select(item => item.Text)], Presentation(turn));
        if (ReplyToE24(last, e24) is { } reply)
            return Answers(reply);
        if (last.Contains("E23:servicio", StringComparison.Ordinal))
        {
            var target = turn.GetProperty("candidates").EnumerateArray()
                .FirstOrDefault(item => item.GetProperty("name").GetString() == "Pedido de service E23");
            if (target.ValueKind == JsonValueKind.Object)
                return JsonSerializer.Serialize(new { actions = new[] { new { kind = "OfferForm", definitionId = target.GetProperty("definitionId").GetGuid() } } });
        }
        if (last.Contains("E23:rafaga", StringComparison.Ordinal))
            return """{"actions":[{"kind":"AnswerFromKnowledge","reply":"Sí, hacemos envíos a Córdoba."},{"kind":"AnswerFromKnowledge","reply":"Podés consultar por tu pedido."},{"kind":"AnswerFromKnowledge","reply":"Gracias por escribir a Grupo Delta."}]}""";
        return """{"actions":[{"kind":"AnswerFromKnowledge","reply":"Sí, hacemos envíos a Córdoba."}]}""";
    }

    // La respuesta nula deja que Resolver oriente en el idioma del canal. No hay una fuente de ventas en este recorrido.
    private static string Answers(string? reply, bool includeSales = false)
    {
        var answer = new { kind = "AnswerFromKnowledge", reply };
        return JsonSerializer.Serialize(new { actions = includeSales ? new[] { answer, answer with { reply = null } } : [answer] });
    }

    private static string? SaturdayHours(JsonElement turn)
    {
        if (!turn.TryGetProperty("confirmedBusinessInformation", out var info) || info.ValueKind != JsonValueKind.Object ||
            !info.TryGetProperty("hours", out var hours)) return null;
        var days = hours.Deserialize<ConversationKnowledgeHours>(AssistantChannelTurnBuilder.Json)?.Days;
        return days is { Count: 7 } && days[5] is { State: ConversationBusinessDayState.Open, Slots: [var slot] }
            ? $"{slot.From} – {slot.To}" : null;
    }

    // El perfil del asistente que contesta viaja en los datos del turno (AssistantChannelTurnBuilder), no en las instrucciones fijas.
    private static string? Presentation(JsonElement turn) =>
        turn.TryGetProperty("profile", out var profile) && profile.ValueKind == JsonValueKind.Object &&
        profile.TryGetProperty("presentation", out var presentation) && presentation.ValueKind == JsonValueKind.String
            ? presentation.GetString() : null;

    // E24: cada respuesta exige el perfil de su asistente (la marca «E24:perfil-…» de su presentación) y Ventas, además, la
    // referencia que escribió la persona y la salida de Soporte en el historial. Un prompt con otro perfil o sin historial falla.
    private static string? ReplyToE24(string last, E24Turn turn) => last switch
    {
        "Consultar un pedido" or "¿Dónde está mi pedido?" when HasE24Reference(turn.Incoming) =>
            turn.As("soporte", "Soporte registró la referencia FICHA24."),
        _ when last.StartsWith("E24:ventas.", StringComparison.Ordinal) =>
            HasE24Reference(turn.Incoming) && turn.Outgoing.Contains("Soporte registró la referencia FICHA24.", StringComparer.Ordinal)
                ? turn.As("ventas", "Ventas retomó la referencia FICHA24.") : "Falta la referencia del intercambio anterior.",
        _ when last.StartsWith("E24:devuelto.", StringComparison.Ordinal) => turn.As("ventas", "Ventas vuelve a atender el chat."),
        _ when last.StartsWith("E24:principal.", StringComparison.Ordinal) => turn.As("principal", "El asistente principal recibió la consulta."),
        _ when last.StartsWith("E24:menu-libre.", StringComparison.Ordinal) =>
            turn.As("principal", "El asistente principal atiende mientras no elegís un equipo."),
        _ when last.StartsWith("E24:baja.", StringComparison.Ordinal) => turn.As("principal", "El asistente principal sigue atendiendo al equipo."),
        _ => null,
    };

    private static bool HasE24Reference(IReadOnlyList<string> history) =>
        history.Contains("Hola, mi referencia de prueba es FICHA24.", StringComparer.Ordinal);

    private sealed record E24Turn(IReadOnlyList<string> Incoming, IReadOnlyList<string> Outgoing, string? Presentation)
    {
        internal const string WrongProfile = "El perfil del asistente no corresponde a este equipo.";

        internal string As(string profile, string reply) =>
            Presentation?.Contains($"E24:perfil-{profile}", StringComparison.Ordinal) == true ? reply : WrongProfile;

        public override string ToString() => nameof(E24Turn);
    }

    private sealed class StubClient : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }
}
