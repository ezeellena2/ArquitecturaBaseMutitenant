using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

/// <summary>Contenido privado cifrado por organización. El chat expone una proyección autorizada de estos datos.</summary>
public sealed record WhatsAppAssistantActionDetails(string? Text, string? Why, IReadOnlyList<ConversationAgentUsedField>? Used,
    IReadOnlyList<SealedWhatsAppConversationButton>? Buttons = null, string? CaseName = null, string? ReasonCode = null)
{
    internal string Write() => JsonSerializer.Serialize(WithBoundedUsedFields());

    public static WhatsAppAssistantActionDetails? Read(string? json)
    {
        if (json is null) return null;
        try { return JsonSerializer.Deserialize<WhatsAppAssistantActionDetails>(json)?.WithBoundedUsedFields(); }
        catch (JsonException) { return null; }
    }

    private WhatsAppAssistantActionDetails WithBoundedUsedFields() => Used is { Count: > ConversationAgentContractLimits.MaxUsedFields }
        ? this with { Used = [.. Used.Take(ConversationAgentContractLimits.MaxUsedFields)] } : this;

    public override string ToString() => nameof(WhatsAppAssistantActionDetails);
}

public sealed record SealedWhatsAppConversationButton(string Text, Guid? DefinitionId = null, Guid? VersionId = null)
{
    public override string ToString() => nameof(SealedWhatsAppConversationButton);
}
