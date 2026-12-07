namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>
/// Copiar un formulario (E17): el nombre y el prefijo de la copia, que nace en borrador con el borrador idéntico al del original y
/// sin versiones, publicaciones ni respuestas. <c>GET …/{id}/copy-proposal</c> propone los dos.
/// </summary>
public sealed record CopyFormHttpRequest(string? Name, string? Prefix)
{
    public override string ToString() => nameof(CopyFormHttpRequest);
}
