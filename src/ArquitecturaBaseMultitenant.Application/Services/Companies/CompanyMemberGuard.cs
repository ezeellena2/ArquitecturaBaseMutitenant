using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Companies;

/// <summary>
/// Toma el lock de la cuenta y del miembro antes de leer su estado o tomar locks de empresa (<c>Account -> member -> company-admin</c>).
/// </summary>
internal sealed class CompanyMemberGuard(
    IMemberReader reader,
    IMemberRepository members,
    ILoginMethodRepository loginMethods)
{
    internal async Task LockByMemberIdAsync(Guid memberId, CancellationToken ct)
    {
        if (await reader.FindUserIdAsync(memberId, ct) is { } userId)
            await loginMethods.LockUserAsync(userId, ct);
        await members.LockAsync(memberId, ct);
    }

    internal async Task<Member?> LockAndGetByUserIdAsync(Guid userId, CancellationToken ct)
    {
        await loginMethods.LockUserAsync(userId, ct);
        var member = await members.GetByUserIdAsync(userId, ct);
        if (member is null) return null;
        await members.LockAsync(member.Id, ct);
        return member;
    }

    internal Task<Member?> GetByIdAsync(Guid memberId, CancellationToken ct) =>
        members.GetByIdAsync(memberId, ct);

    internal Task<MemberRow?> FindByUserIdAsync(Guid userId, CancellationToken ct) =>
        reader.FindByUserIdAsync(userId, ct);
}
