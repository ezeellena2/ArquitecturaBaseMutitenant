namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;

/// <summary>Origen público configurado para enlaces generados fuera de una petición.</summary>
public interface IPublicOrigin
{
    Uri? Value { get; }

    /// <summary>Compone un destino desde el origen configurado; sin origen conserva el path relativo.</summary>
    string Absolute(string path) => Value is { } origin ? new Uri(origin, path).AbsoluteUri : path;

    /// <summary>
    /// Si el encabezado <c>Origin</c> recibido es exactamente el origen público (esquema, host y puerto); false sin origen
    /// configurado o con un valor que no es una URL absoluta. Lo comparten las rutas de Plataforma que aceptan métodos no seguros.
    /// </summary>
    bool IsSameOrigin(string? sentOrigin) =>
        Value is { } origin
        && Uri.TryCreate(sentOrigin, UriKind.Absolute, out var sent)
        && Uri.Compare(sent, origin, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
}
