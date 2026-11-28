using ArquitecturaBaseMultitenant.Application.Models.Common;

namespace ArquitecturaBaseMultitenant.Application.Models.Auth;

/// <summary>El consentimiento se guarda junto a la identidad al verificar el código.</summary>
public sealed record VerifySignupRequest(string? Email, string? Code, bool AcceptedTerms,
    string? Culture = null, string? TimeZoneId = null, PhoneInputRequest? Phone = null, string? Channel = null)
{
    public override string ToString() => nameof(VerifySignupRequest);
}
