namespace ArquitecturaBaseMultitenant.Api.Hosting;

/// <summary>
/// Topes del cuerpo de un pedido (KAN-685). <see cref="Default"/> es el de Kestrel para toda ruta; la que recibe un archivo o
/// un texto largo declara el suyo con <c>[RequestSizeLimit]</c>.
/// </summary>
public static class RequestBodyLimits
{
    public const long Default = 1024 * 1024;

    /// <summary>Publicar un documento legal manda el texto entero en cada cultura.</summary>
    public const long LegalDocument = 2 * Default;
}
