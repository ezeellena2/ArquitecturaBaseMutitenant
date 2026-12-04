using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Identity;

/// <summary>
/// Lee únicamente el idioma preferido de una cuenta pública activa y vigente (E14, T6 y T10), por identificador o por teléfono
/// verificado, sin exponer datos personales ni cuentas de operadores de Plataforma.
/// </summary>
internal sealed class AccountCultureReader(ApplicationDbContext context) : IAccountCultureReader
{
    public async Task<string?> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty) return null;
        var culture = await context.Users.AsNoTracking()
            .Where(user => user.Id == userId
                && user.Status == UserStatus.Active
                && user.DeletedAtUtc == null
                && !user.IsPlatformOperator)
            .Select(user => user.Culture)
            .FirstOrDefaultAsync(cancellationToken);
        return string.IsNullOrWhiteSpace(culture) ? null : culture;
    }

    public async Task<string?> FindByVerifiedPhoneAsync(string phoneNumber, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber)) return null;
        var trimmed = phoneNumber.Trim();
        var culture = await (from method in context.LoginMethods.AsNoTracking()
                             join user in context.Users.AsNoTracking() on method.UserId equals user.Id
                             where method.Type == LoginMethodType.Phone
                                 && method.Value == trimmed
                                 && method.VerifiedAtUtc != null
                                 && user.Status == UserStatus.Active
                                 && user.DeletedAtUtc == null
                                 && !user.IsPlatformOperator
                             select user.Culture)
            .FirstOrDefaultAsync(cancellationToken);
        return string.IsNullOrWhiteSpace(culture) ? null : culture;
    }
}
