namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IWhatsAppAssistantLabelReader
{
    Task<IReadOnlyList<WhatsAppMessageAssistantRow>> ReadAsync(IReadOnlyCollection<Guid> actionIds, CancellationToken ct);
}

public sealed record WhatsAppMessageAssistantRow(Guid ActionId, Guid? AgentId, string Kind);
