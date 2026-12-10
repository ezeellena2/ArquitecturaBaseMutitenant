using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;

namespace ArquitecturaBaseMultitenant.Api.Idempotency;

[AttributeUsage(AttributeTargets.Method)]
public sealed class IdempotencyDurableAttribute(Type verifierType) : Attribute
{
    public IdempotencyDurableAttribute()
        : this(typeof(DurableIdempotencyAdapter))
    {
    }

    /// <summary>Conserva la huella de un multipart ilegible y su 400 genérico, sin guardar ni el cuerpo ni la respuesta.</summary>
    public bool RememberMalformedMultipart { get; set; }

    public Type VerifierType { get; } = typeof(IIdempotentRequestVerifier).IsAssignableFrom(verifierType)
        ? verifierType : throw new ArgumentException("A durable request verifier is required.", nameof(verifierType));
}
