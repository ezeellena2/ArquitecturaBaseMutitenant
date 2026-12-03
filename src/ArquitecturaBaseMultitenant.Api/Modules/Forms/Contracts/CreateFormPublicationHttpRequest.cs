namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>Iniciar una publicación en WhatsApp con el <c>contentHash</c> que devolvió <c>publication-checks</c> (E14, §5 y T8).</summary>
public sealed record CreateFormPublicationHttpRequest(string? ContentHash);
