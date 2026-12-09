using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using OpenIddict.EntityFrameworkCore.Models;

namespace ArquitecturaBaseMultitenant.Infrastructure.Identity.OpenIddict;

internal sealed class LiveNoticeTokenReader(ApplicationDbContext context) : ILiveNoticeTokenReader
{
    public Task<bool> IsValidAsync(Guid tokenId, CancellationToken cancellationToken) =>
        context.Set<OpenIddictEntityFrameworkCoreToken<Guid>>().AsNoTracking()
            .AnyAsync(token => token.Id == tokenId && token.Status == OpenIddictConstants.Statuses.Valid,
                cancellationToken);
}
