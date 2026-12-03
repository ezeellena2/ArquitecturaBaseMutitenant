namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>El estado de una publicación en WhatsApp (E14, §3 y §6).</summary>
public enum FormPublicationState
{
    Accepted,
    Preparing,
    Publishing,
    Unconfirmed,
    NeedsReview,
    ActivationPending,
    Published,
    Failed,
}
