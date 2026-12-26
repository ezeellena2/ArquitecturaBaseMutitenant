using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Tenancy;

/// <summary>
/// Le suma a un error de la organización activa su nombre y su id, así la pantalla dice de cuál habla y no la confunde con otra.
/// </summary>
internal static class TenantErrorDetails
{
    public static async Task<Error> WithOrganizationAsync(this Error error, Guid tenantId, ITenantReader tenants,
        CancellationToken cancellationToken)
    {
        if (await tenants.FindByIdAsync(tenantId, cancellationToken) is not { } organization) return error;
        return error with
        {
            Metadata = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["organizationName"] = organization.Name,
                ["tenantId"] = tenantId.ToString("D", CultureInfo.InvariantCulture),
            },
        };
    }
}
