using ArquitecturaBaseMultitenant.Application.Models.Common;

namespace ArquitecturaBaseMultitenant.Application.Models.Auth;

/// <summary>Pide el código; la aceptación vuelve a validarse cuando se crea la cuenta.</summary>
public sealed record SignupRequest(string? Email, bool AcceptedTerms,
    string? Culture = null, string? TimeZoneId = null, PhoneInputRequest? Phone = null, string? Channel = null)
    : ILoginCodeDestinationRequest
{
    public override string ToString() => nameof(SignupRequest);
}
