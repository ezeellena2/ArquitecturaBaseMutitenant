using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Identity;

internal sealed class UserDisplayNameReader(ApplicationDbContext context) : IUserDisplayNameReader
{
    public async Task<IReadOnlyDictionary<Guid, string>> FindAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.ToArray();
        return await NamedAccounts().Where(user => ids.Contains(user.Id))
            .Select(user => new { user.Id, Name = user.DisplayName! })
            .ToDictionaryAsync(user => user.Id, user => user.Name, cancellationToken);
    }

    internal IQueryable<UserDisplayNameRow> Project(IQueryable<Guid> authorizedUserIds) =>
        NamedAccounts().Where(user => authorizedUserIds.Contains(user.Id))
            .Select(user => new UserDisplayNameRow { Id = user.Id, Name = user.DisplayName! });

    public async Task<IReadOnlyDictionary<Guid, string>> FindLabelsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var users = await context.Users.AsNoTracking()
            .Where(user => userIds.Contains(user.Id) && user.DeletedAtUtc == null && user.DeletionLeaseId == null)
            .Select(user => new { user.Id, user.DisplayName, user.Email })
            .ToListAsync(cancellationToken);
        var labels = new Dictionary<Guid, string>();
        foreach (var user in users)
        {
            if (!string.IsNullOrWhiteSpace(user.DisplayName)) labels[user.Id] = user.DisplayName;
            else if (Email.Create(user.Email) is { IsSuccess: true } email) labels[user.Id] = email.Value.MaskedDisplayValue;
        }

        return labels;
    }

    private IQueryable<ApplicationUser> NamedAccounts() => context.Users.AsNoTracking()
        .Where(user => user.DeletedAtUtc == null && user.DeletionLeaseId == null
            && user.DisplayName != null && user.DisplayName != string.Empty);
}

internal sealed class UserDisplayNameRow
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
}
