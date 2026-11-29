using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Interceptors;

/// <summary>Convierte Delete en una marca de borrado lógico.</summary>
internal sealed class SoftDeleteInterceptor(ICurrentUser currentUser, TimeProvider timeProvider) : BeforeSaveInterceptor
{
    protected override void BeforeSave(DbContext context)
    {
        var deleted = context.ChangeTracker.Entries<ISoftDeletable>()
            .Where(entry => entry.State == EntityState.Deleted)
            .ToArray();
        if (deleted.Length == 0)
        {
            return;
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        foreach (var entry in deleted)
        {
            entry.State = EntityState.Unchanged;
            var isDeleted = entry.Property(nameof(ISoftDeletable.IsDeleted));
            isDeleted.CurrentValue = true;
            isDeleted.IsModified = true;
            var deletedAtUtc = entry.Property(nameof(ISoftDeletable.DeletedAtUtc));
            deletedAtUtc.CurrentValue = nowUtc;
            deletedAtUtc.IsModified = true;
            var deletedBy = entry.Property(nameof(ISoftDeletable.DeletedBy));
            deletedBy.CurrentValue = currentUser.UserId;
            deletedBy.IsModified = true;
        }
    }
}
