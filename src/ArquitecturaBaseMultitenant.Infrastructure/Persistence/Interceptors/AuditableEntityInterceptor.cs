using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Interceptors;

/// <summary>Completa actor y tiempo de creación o modificación.</summary>
internal sealed class AuditableEntityInterceptor(ICurrentUser currentUser, TimeProvider timeProvider)
    : BeforeSaveInterceptor
{
    protected override void BeforeSave(DbContext context)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        foreach (var entry in context.ChangeTracker.Entries<IAuditable>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Property(nameof(IAuditable.CreatedAtUtc)).CurrentValue = nowUtc;
                entry.Property(nameof(IAuditable.CreatedBy)).CurrentValue = currentUser.UserId;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Property(nameof(IAuditable.ModifiedAtUtc)).CurrentValue = nowUtc;
                entry.Property(nameof(IAuditable.ModifiedBy)).CurrentValue = currentUser.UserId;
            }
        }
    }
}
