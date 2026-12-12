namespace ArquitecturaBaseMultitenant.Application.Models.Quotas;

/// <summary>Propósitos durables de cuotas de organización. Sus valores se persisten.</summary>
public enum WindowQuotaPurpose
{
    AssistantReply = 1,
    AssistantFormOffer = 2,
    DocumentRead = 3,
    DocumentReread = 4,
}
