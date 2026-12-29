using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;

/// <summary>
/// Las herramientas de un turno y el lugar que hay para lo que traen. Lo que no entra en el pedido siguiente no corta la respuesta: a la IA
/// le llega un aviso, para que lo pida de nuevo con menos filas o se lo diga a la persona. La conversación y los adjuntos que no entran por
/// sí solos la siguen cortando.
/// </summary>
internal sealed partial class AssistantTurnRunner
{
    /// <summary>
    /// Lo que tiene que quedar libre para que la respuesta siga: lo que la IA puede escribir en el paso siguiente y un aviso por cada herramienta
    /// que pida. Se guarda antes de darle el registro de la pantalla o una lectura, porque lo que ya se le mandó no se puede achicar: su
    /// razonamiento vale solo con la conversación exacta que lo produjo, y si algo anterior cambia el proveedor puede rechazar el pedido.
    /// </summary>
    internal const int RoomToContinue = 8_192;

    private static bool LeavesRoom(TurnRun run, IReadOnlyList<ChatMessage> screen) =>
        AssistantTurnContextGuard.Tokens([.. run.Turn.Messages, .. screen], run.Turn.Tools, run.Turn.Binding) + RoomToContinue
            <= AssistantTechnicalLimits.MaxInputTokens;

    /// <summary>
    /// Las herramientas que pidió el proveedor, de a una y anotadas, con lo que se le contesta en el pedido número <paramref name="readAt"/>;
    /// null si una falla, con el turno fallado. Cada una arranca contestada con el aviso: así, lo que trae la primera nunca deja sin lugar a
    /// la respuesta de las que faltan.
    /// </summary>
    private static async Task<ChatMessage?> RunToolsAsync(TurnRun run, IReadOnlyList<ChatMessage> messages, IReadOnlyList<FunctionCallContent> calls,
        int readAt, TurnOutcome outcome, HashSet<string> discovered, CancellationToken ct)
    {
        var (service, turn, lease) = (run.Service, run.Turn, run.Lease);
        var isLastCall = readAt == AssistantTechnicalLimits.MaxCallsPerTurn;
        var notice = TooLargeNotice(run, isLastCall);
        var results = calls.Select(call => new FunctionResultContent(call.CallId, notice)).ToArray();
        var answer = new ChatMessage(ChatRole.Tool, [.. results]);
        // Después de la última llamada no sigue nada: ahí se puede ocupar todo.
        var room = AssistantTechnicalLimits.MaxInputTokens - (isLastCall ? 0 : RoomToContinue)
            - AssistantTurnContextGuard.Tokens(messages, turn.Tools, turn.Binding);
        foreach (var (index, function) in calls.Index())
        {
            if (!turn.Tools.Any(tool => tool.Name == function.Name)) { outcome.Fail(AssistantErrors.QuickQueryNotAvailable.Code); return null; }
            var running = await service.RecordToolAsync(turn.TurnId, lease, function.Name, AssistantToolState.Running, ct);
            if (running.IsFailure) { outcome.Fail(running.Error.Code); return null; }
            var arguments = JsonSerializer.SerializeToElement(function.Arguments ?? new Dictionary<string, object?>());
            var result = await service.ExecuteToolAsync(turn, function.Name, arguments, Admit, ct);
            if (result.IsFailure)
            {
                outcome.Fail(result.Error.Code);
                await service.RecordToolAsync(turn.TurnId, lease, function.Name, AssistantToolState.Failed, ct);
                return null;
            }

            var completed = await service.RecordToolAsync(turn.TurnId, lease, function.Name, AssistantToolState.Complete, ct);
            if (completed.IsFailure) { outcome.Fail(completed.Error.Code); return null; }
            // La consulta dejó las opciones en el mensaje y sus permisos vinculados al turno. Esperar la elección
            // evita que otra llamada al modelo elija por la persona. El checkpoint revalida antes de publicar.
            if (result.Value.Choices is { Count: > 0 })
            {
                var question = AssistantTexts.GetIn("Context.SelectCompany", CultureInfo.GetCultureInfo(run.Candidate.Actor.Culture));
                var saved = await service.CheckpointAsync(turn.TurnId, lease, question, null, false, ct);
                if (saved.IsFailure) outcome.Fail(saved.Error.Code);
                return null;
            }
            results[index].Result = result.Value.Data;
            discovered.UnionWith(result.Value.DiscoveredTools);

            // Lo que pesa menos que el aviso va siempre, porque cambiarlo no hace lugar: un rechazo, o una propuesta que ya quedó preparada.
            AssistantToolExecution Admit(AssistantToolExecution execution)
            {
                var withNotice = AssistantTurnContextGuard.Tokens(answer);
                results[index].Result = execution.Data;
                var withData = AssistantTurnContextGuard.Tokens(answer);
                return withData <= withNotice || withData <= room ? execution : new AssistantToolExecution(notice, []);
            }
        }

        return answer;
    }

    /// <summary>Reemplaza únicamente las precargas propias, incluso cuando la herramienta ya estaba ofrecida.</summary>
    private static void ReplacePreloads(AssistantTurnExecution previous, AssistantTurnExecution current, List<ChatMessage> messages)
    {
        foreach (var (name, pair) in previous.ToolContext)
        {
            var index = messages.IndexOf(pair[0]);
            if (index < 0) continue;
            messages.RemoveRange(index, pair.Length);
            if (current.ToolContext.TryGetValue(name, out var live)) messages.InsertRange(index, live);
        }
    }

    /// <summary>Una búsqueda admitida solo amplía el siguiente paso y dentro de lo autorizado al iniciar el turno.</summary>
    private static AssistantTurnExecution Expand(AssistantTurnExecution turn, List<ChatMessage> messages, HashSet<string> discovered)
    {
        var found = turn.DeferredTools.Where(tool => discovered.Contains(tool.Name)).ToArray();
        if (found.Length == 0) return turn;
        var extra = found.Where(tool => turn.ToolContext.ContainsKey(tool.Name))
            .SelectMany(tool => turn.ToolContext[tool.Name]).ToArray();
        AITool[] next = [.. turn.Tools, .. found];
        if (!AssistantTurnContextGuard.Fits([.. messages, .. extra], next, turn.Binding)) return turn;
        messages.AddRange(extra);
        return turn with { Tools = next, DeferredTools = turn.DeferredTools.Except(found).ToArray() };
    }

    /// <summary>El aviso en el idioma de quien pregunta. Si la IA lo lee en su última llamada, ya no puede volver a pedir.</summary>
    private static string TooLargeNotice(TurnRun run, bool isLastCall) => AssistantProviderJson.Serialize(new
    {
        outcome = "tooLarge",
        message = AssistantTexts.GetIn(isLastCall ? "Context.ResultTooLargeLastCall" : "Context.ResultTooLarge",
            CultureInfo.GetCultureInfo(run.Candidate.Actor.Culture)),
    });
}
