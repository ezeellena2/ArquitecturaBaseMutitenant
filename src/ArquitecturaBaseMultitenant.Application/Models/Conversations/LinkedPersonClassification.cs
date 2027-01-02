namespace ArquitecturaBaseMultitenant.Application.Models.Conversations;

/// <summary>Hay que clasificar juntos los últimos <c>NewCount</c>, que llegaron de corrido. Los anteriores solo dan contexto.</summary>
public sealed record LinkedPersonClassification(Guid MessageId, Guid ChannelId, Guid ChatId, IReadOnlyList<ConversationTurnMessage> Messages,
    int NewCount = 1)
{
    public override string ToString() => nameof(LinkedPersonClassification);
}

/// <summary>
/// <c>Question</c>: un dato, un reporte, cómo se hace algo, un cambio o algo que no le anda. <c>Authoring</c>: armar un formulario o un
/// catálogo. <c>Mixed</c>: una consulta y además otra cosa, como un aviso para una persona. <c>Unclear</c> depende de lo último que recibió. Lo demás es <c>Other</c>.
/// </summary>
public enum LinkedPersonIntent { Other, Question, Authoring, Unclear, Mixed }
