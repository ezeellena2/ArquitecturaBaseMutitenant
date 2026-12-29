using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Contexto privado de la respuesta y de sus opciones. El proveedor solo devuelve la acción y la posición.</summary>
public sealed record WhatsAppResponseMenu(Guid ChannelId, Guid? CompanyId, Guid? TeamId, StructuredRecipient Sender,
    uint Version, uint? KnowledgeVersion, bool RequiresKnowledge)
{
    public bool Interactive { get; init; } = true;
    public int Offset { get; init; }
    public IReadOnlyList<WhatsAppResponseMenuRow>? Rows { get; init; }
    public WhatsAppResponseMenuRow? Answer { get; init; }

    internal static IReadOnlyList<WhatsAppReplyButton> Buttons(Guid actionId, string culture) =>
    [
        new(WhatsAppAssistantButtonPayload.Create(actionId, 0), WhatsAppTexts.Get("Menu.Open", culture)),
        new(WhatsAppAssistantButtonPayload.Create(actionId, 1), WhatsAppTexts.Get("Menu.PersonButton", culture)),
    ];

    internal IReadOnlyList<WhatsAppReplyButton>? ListRows(Guid actionId, string culture) =>
        Rows?.Select((row, index) => new WhatsAppReplyButton(WhatsAppDocumentChoicePayload.Create(actionId, index),
            row.Title(culture))).ToArray();

    public override string ToString() => nameof(WhatsAppResponseMenu);
}

/// <summary>Destino sellado cuando se muestra la lista. No conserva la respuesta del bot ni datos del formulario.</summary>
public sealed record WhatsAppResponseMenuRow(WhatsAppDocumentMenuOption? Option = null, Guid? DefinitionId = null,
    Guid? VersionId = null, string? Name = null, bool More = false, bool Person = false)
{
    internal string Title(string culture)
    {
        var label = Option is not null ? "▸ " + Option.Label
            : Person ? "☏ " + WhatsAppTexts.Get("Menu.Person", culture)
            : More ? "→ " + WhatsAppTexts.Get("Menu.More", culture) : "▤ " + Name;
        return TextNormalizer.Truncate(label, WhatsAppOutboundMessage.MaxListRowTitle)!;
    }

    public override string ToString() => nameof(WhatsAppResponseMenuRow);
}
