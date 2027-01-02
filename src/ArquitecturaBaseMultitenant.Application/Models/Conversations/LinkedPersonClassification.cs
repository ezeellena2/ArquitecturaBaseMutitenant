namespace ArquitecturaBaseMultitenant.Application.Models.Conversations;

/// <summary>El mensaje que hay que clasificar es el último. Los anteriores solo dan contexto.</summary>
public sealed record LinkedPersonClassification(Guid MessageId, Guid ChannelId, Guid ChatId, IReadOnlyList<ConversationTurnMessage> Messages)
{
    public override string ToString() => nameof(LinkedPersonClassification);
}

/// <summary>
/// <c>Question</c>: un dato, un reporte, cómo se hace algo, un cambio o algo que no le anda. <c>Authoring</c>: armar un formulario o un
/// catálogo. <c>Unclear</c> depende de lo último que recibió. Lo demás es <c>Other</c>.
/// </summary>
public enum LinkedPersonIntent { Other, Question, Authoring, Unclear }
