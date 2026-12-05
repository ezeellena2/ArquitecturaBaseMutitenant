using System.Security.Cryptography;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;

/// <summary>Protege el contenido del outbox y ofertas selladas de sesión mientras esperan procesarse.</summary>
public interface IPayloadProtector
{
    string Protect(string payload);

    string Unprotect(string protectedPayload);

    /// <summary>Cifra con un subpropósito adicional atado al alcance (por ejemplo el id de la organización, E14 §3 y T19).</summary>
    string Protect(string payload, Guid scopeId) => Protect(payload);

    string Unprotect(string protectedPayload, Guid scopeId) => Unprotect(protectedPayload);

    /// <summary>
    /// Lo que el anillo no abre con ese alcance (una clave retirada o un cifrado de otro alcance) se lee como <c>null</c>, sin romper el
    /// proceso de su fila (ADR 0065): siempre va a dar lo mismo, así que no es una falla técnica que se reintenta.
    /// </summary>
    string? TryUnprotect(string protectedPayload, Guid scopeId) => OpenOrNull(() => Unprotect(protectedPayload, scopeId));

    /// <summary>Lo mismo sin alcance: lo que el anillo ya no abre, como el nombre del perfil de una entrada con una clave perdida, es <c>null</c>.</summary>
    string? TryUnprotect(string protectedPayload) => OpenOrNull(() => Unprotect(protectedPayload));

    private static string? OpenOrNull(Func<string> unprotect)
    {
        try
        {
            return unprotect();
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
