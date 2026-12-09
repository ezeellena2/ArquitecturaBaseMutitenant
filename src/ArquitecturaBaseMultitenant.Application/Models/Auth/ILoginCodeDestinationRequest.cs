using ArquitecturaBaseMultitenant.Application.Models.Common;

namespace ArquitecturaBaseMultitenant.Application.Models.Auth;

internal interface ILoginCodeDestinationRequest
{
    string? Email { get; }
    PhoneInputRequest? Phone { get; }
    string? Channel { get; }
}
