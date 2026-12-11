using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Cómo filtra una pregunta «De un catálogo» las opciones de un campo con papel «Filtro» (E16): con un valor fijo o con el dato de
/// la persona que lo recibe.
/// </summary>
public enum FormRecipientFilterMode
{
    [JsonStringEnumMemberName("fixed")] Fixed,
    [JsonStringEnumMemberName("recipient")] Recipient,
    [JsonStringEnumMemberName("answer")] Answer,
}
