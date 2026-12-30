namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>El turno compara también el alcance original sin enviar la identidad ni el período al modelo.</summary>
internal sealed record HelpdeskReplyPage(string Url, IReadOnlyList<HelpdeskReply> Items)
{
    internal required HelpdeskThreadScopeRow Thread { get; init; }

    internal bool SameContent(HelpdeskReplyPage other) =>
        Thread == other.Thread && Url == other.Url && Items.SequenceEqual(other.Items);

    public override string ToString() => nameof(HelpdeskReplyPage);
}

/// <summary>Solo el texto y sus fechas. Quedan fuera los autores, identificadores internos y acuses.</summary>
internal sealed record HelpdeskReply(string Text, DateTime CreatedAtUtc, DateTime? EditedAtUtc)
{
    public override string ToString() => nameof(HelpdeskReply);
}
