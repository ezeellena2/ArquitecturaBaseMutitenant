namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Intento para la marca persistida. El texto nunca forma parte de la cola ni del registro.</summary>
public sealed record HelpdeskOutgoing(HelpdeskTicketTarget Target, string JiraId, Guid MessageId,
    bool Reopen, bool CheckOnly, string Text, bool IsJoin = false)
{
    public override string ToString() => nameof(HelpdeskOutgoing);
}
