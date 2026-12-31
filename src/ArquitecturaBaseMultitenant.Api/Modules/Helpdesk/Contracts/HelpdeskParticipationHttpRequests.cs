namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;

/// <summary>Solo el título del borrador llega a la búsqueda de coincidencias.</summary>
public sealed record HelpdeskSimilarHttpRequest(string? Title)
{
    public override string ToString() => nameof(HelpdeskSimilarHttpRequest);
}

/// <summary>La persona confirma la versión que leyó y puede adjuntar una aclaración de texto.</summary>
public sealed record HelpdeskJoinHttpRequest(string? Text, uint? Version)
{
    public override string ToString() => nameof(HelpdeskJoinHttpRequest);
}
