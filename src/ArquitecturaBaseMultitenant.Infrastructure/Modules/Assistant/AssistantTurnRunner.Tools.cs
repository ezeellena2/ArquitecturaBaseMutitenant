using System.Globalization;
using System.Text;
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
    /// <summary>Lo que tiene que quedar libre después del registro de la pantalla: una consulta de diez filas y lo que la IA escribe para pedirla.</summary>
    private const int RoomAfterScreen = 8_192;

    private static bool LeavesRoom(TurnRun run, IReadOnlyList<ChatMessage> screen) =>
        AssistantTurnContextGuard.Tokens([.. run.Turn.Messages, .. screen], run.Turn.Tools, run.Turn.Binding) + RoomAfterScreen
            <= AssistantTechnicalLimits.MaxInputTokens;

    /// <summary>
    /// Lo que escribe la IA entre una lectura y otra también ocupa. Si con eso el pedido ya no entra, la lectura más grande de esta respuesta,
    /// que ya leyó, se cambia por el aviso, y así hasta que entre o no quede ninguna para cambiar.
    /// </summary>
    private static void MakeRoom(TurnRun run, IReadOnlyList<ChatMessage> messages, string notice)
    {
        while (!AssistantTurnContextGuard.Fits(messages, run.Turn.Tools, run.Turn.Binding))
        {
            var largest = messages.Skip(run.Turn.Messages.Count).SelectMany(message => message.Contents).OfType<FunctionResultContent>()
                .MaxBy(result => Bytes(result.Result));
            if (largest is null || Bytes(largest.Result) <= Bytes(notice)) return;
            largest.Result = notice;
        }

        static int Bytes(object? result) => Encoding.UTF8.GetByteCount(result as string ?? string.Empty);
    }

    /// <summary>
    /// Las herramientas que pidió el proveedor, de a una y anotadas, con lo que se le contesta en el pedido número <paramref name="readAt"/>;
    /// null si una falla, con el turno fallado. Cada una arranca contestada con el aviso: así, lo que trae la primera nunca deja sin lugar a
    /// la respuesta de las que faltan.
    /// </summary>
    private static async Task<ChatMessage?> RunToolsAsync(TurnRun run, IReadOnlyList<ChatMessage> messages, IReadOnlyList<FunctionCallContent> calls,
        int readAt, TurnOutcome outcome, CancellationToken ct)
    {
        var (service, turn, lease) = (run.Service, run.Turn, run.Lease);
        var notice = TooLargeNotice(run, readAt);
        var results = calls.Select(call => new FunctionResultContent(call.CallId, notice)).ToArray();
        var answer = new ChatMessage(ChatRole.Tool, [.. results]);
        MakeRoom(run, [.. messages, answer], notice);
        var used = AssistantTurnContextGuard.Tokens(messages, turn.Tools, turn.Binding);
        foreach (var (index, function) in calls.Index())
        {
            if (!turn.Tools.Any(tool => tool.Name == function.Name)) { outcome.Fail(AssistantErrors.QuickQueryNotAvailable.Code); return null; }
            var running = await service.RecordToolAsync(turn.TurnId, lease, function.Name, AssistantToolState.Running, ct);
            if (running.IsFailure) { outcome.Fail(running.Error.Code); return null; }
            var arguments = JsonSerializer.SerializeToElement(function.Arguments ?? new Dictionary<string, object?>());
            var result = await service.ExecuteToolAsync(turn.TurnId, lease, function.Name, arguments, turn.DocumentAuthoringExample, Admit, ct);
            if (result.IsFailure)
            {
                outcome.Fail(result.Error.Code);
                await service.RecordToolAsync(turn.TurnId, lease, function.Name, AssistantToolState.Failed, ct);
                return null;
            }

            var completed = await service.RecordToolAsync(turn.TurnId, lease, function.Name, AssistantToolState.Complete, ct);
            if (completed.IsFailure) { outcome.Fail(completed.Error.Code); return null; }
            results[index].Result = result.Value.Data;

            // Lo que pesa menos que el aviso va siempre, porque cambiarlo no hace lugar: un rechazo, o una propuesta que ya quedó preparada.
            AssistantToolExecution Admit(AssistantToolExecution execution)
            {
                var withNotice = AssistantTurnContextGuard.Tokens(answer);
                results[index].Result = execution.Data;
                var withData = AssistantTurnContextGuard.Tokens(answer);
                return withData <= withNotice || used + withData <= AssistantTechnicalLimits.MaxInputTokens
                    ? execution : new AssistantToolExecution(notice, []);
            }
        }

        return answer;
    }

    /// <summary>El aviso en el idioma de quien pregunta. En la última llamada, <paramref name="readAt"/>, la IA ya no puede volver a pedir.</summary>
    private static string TooLargeNotice(TurnRun run, int readAt) => AssistantProviderJson.Serialize(new
    {
        outcome = "tooLarge",
        message = AssistantTexts.GetIn(readAt < AssistantTechnicalLimits.MaxCallsPerTurn ? "Context.ResultTooLarge" : "Context.ResultTooLargeLastCall",
            CultureInfo.GetCultureInfo(run.Candidate.Actor.Culture)),
    });
}
