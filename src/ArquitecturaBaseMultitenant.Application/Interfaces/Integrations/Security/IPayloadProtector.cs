namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;

/// <summary>Protege el contenido del outbox y ofertas selladas de sesión mientras esperan procesarse.</summary>
public interface IPayloadProtector
{
    string Protect(string payload);

    string Unprotect(string protectedPayload);

    /// <summary>Cifra con un subpropósito adicional atado al alcance (por ejemplo el id de la organización, E14 §3 y T19).</summary>
    string Protect(string payload, Guid scopeId) => Protect(payload);

    string Unprotect(string protectedPayload, Guid scopeId) => Unprotect(protectedPayload);
}
