using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Proyecta los métodos de ingreso de la cuenta solicitada para mostrarlos y administrarlos. No entrega entidades seguidas por EF ni autoriza por sí mismo el acceso.</summary>
internal sealed class LoginMethodReader(ApplicationDbContext context) : ILoginMethodReader
{
    // Soporte solo necesita verificar titularidad en la consulta final, sin extraer el número ni otra vez la cuenta.
    internal static IQueryable<Guid> VerifiedPhoneOwners(ApplicationDbContext db, Guid tenantId, Guid? methodId) =>
        db.LoginMethods.AsNoTracking().Where(method => method.Id == methodId && method.Type == LoginMethodType.Phone
            && method.VerifiedAtUtc != null && (method.ManagedByTenantId == null || method.ManagedByTenantId == tenantId))
            .Select(method => method.UserId);

    // Para una cita se exige el método exacto. El dueño del aviso valida su organización antes de entregar el enlace.
    internal static Task<NoticeAccount?> FindNoticeAccountAsync(ApplicationDbContext db, Guid userId,
        Guid? tenantId, Guid? quotedMethodId, CancellationToken ct) =>
        db.Users.AsNoTracking().Where(user => user.Id == userId && user.Status == UserStatus.Active
                && !user.IsPlatformOperator && user.DeletedAtUtc == null && user.DeletionLeaseId == null)
            .Select(user => new NoticeAccount(user.Culture,
                db.LoginMethods.Where(method => method.UserId == user.Id && method.Type == LoginMethodType.Phone
                        && method.VerifiedAtUtc != null && (quotedMethodId != null ? method.Id == quotedMethodId
                            : method.ManagedByTenantId == null || method.ManagedByTenantId == tenantId))
                    .OrderByDescending(method => method.IsPrimary).ThenBy(method => method.Id)
                    .Select(method => new NoticePhone(method.Id, method.Value, method.VerifiedAtUtc!.Value)).FirstOrDefault()))
            .SingleOrDefaultAsync(ct);

    internal sealed record NoticeAccount(string Culture, NoticePhone? Phone);
    internal sealed record NoticePhone(Guid Id, string Value, DateTime VerifiedAtUtc);

    public async Task<IReadOnlyList<LoginMethodRow>> ListByUserIdAsync(Guid userId, CancellationToken cancellationToken) =>
        await context.LoginMethods.AsNoTracking()
            .Where(method => method.UserId == userId)
            .OrderByDescending(method => method.IsPrimary)
            .ThenBy(method => method.Type)
            .ThenBy(method => method.Id)
            .Select(method => new LoginMethodRow(method.Id, method.Type, method.Value,
                method.IsPrimary, method.VerifiedAtUtc, method.ManagedByTenantId, method.ContactEmail,
                method.InvitationOriginTenantId))
            .ToArrayAsync(cancellationToken);
}
