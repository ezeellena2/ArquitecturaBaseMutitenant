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
    string? TryUnprotect(string protectedPayload, Guid scopeId)
    {
        try
        {
            return Unprotect(protectedPayload, scopeId);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
