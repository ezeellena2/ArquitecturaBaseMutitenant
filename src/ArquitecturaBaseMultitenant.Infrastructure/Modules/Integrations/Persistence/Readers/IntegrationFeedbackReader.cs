using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Readers;

internal sealed class IntegrationFeedbackReader(ApplicationDbContext context) : IIntegrationFeedbackReader
{
    public Task<bool> ExistsCredentialAsync(Guid credentialId, CancellationToken cancellationToken) =>
        context.Set<IntegrationCredential>().AsNoTracking().AnyAsync(row => row.Id == credentialId, cancellationToken);

    public Task<PagedResult<IntegrationFeedbackRow>> ListAsync(Guid credentialId, ListIntegrationFeedbackRequest request,
        CancellationToken cancellationToken) => context.Set<IntegrationFeedback>().AsNoTracking()
            .Where(row => row.CredentialId == credentialId).OrderByDescending(row => row.CreatedAtUtc).ThenByDescending(row => row.Id)
            .Select(row => new IntegrationFeedbackRow(row.Id, row.Kind, row.Tool, row.Detail, row.TraceId, row.CreatedAtUtc))
            .ToPagedResultAsync(request, cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListOrganizationsWithExpiredAsync(DateTime beforeUtc,
        CancellationToken cancellationToken) => await context.Database.SqlQuery<Guid>(
            $"""SELECT id AS "Value" FROM tenant.list_organizations_with_expired_integration_feedback({beforeUtc}) AS id""")
            .ToArrayAsync(cancellationToken);

    public async Task<int> FindRetentionDaysAsync(CancellationToken cancellationToken) =>
        await context.PlatformSettings.AsNoTracking().Where(row => row.Id == PlatformSettings.SingletonId)
            .Select(row => (int?)row.IntegrationFeedbackRetentionDays).SingleOrDefaultAsync(cancellationToken)
            ?? PlatformSettingsLimits.DefaultIntegrationFeedbackRetentionDays;
}
