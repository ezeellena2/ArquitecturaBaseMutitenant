using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Identity;

/// <summary>Resuelve los nombres visibles de las cuentas por lote y respeta las bajas al mostrar autoría.</summary>
internal sealed class UserDisplayNameReader(ApplicationDbContext context) : IUserDisplayNameReader
{
    public async Task<IReadOnlyDictionary<Guid, string>> FindAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.ToArray();
        return await NamedAccounts().Where(user => ids.Contains(user.Id))
            .Select(user => new { user.Id, Name = user.DisplayName! })
            .ToDictionaryAsync(user => user.Id, user => user.Name, cancellationToken);
    }

    /// <summary>Una cuenta sin nombre conserva su autoría sin mostrar su correo. Si comenzó la baja se omite.</summary>
    internal Task<Dictionary<Guid, string>> FindAuthorsAsync(Guid[] userIds, string unnamed, CancellationToken ct) =>
        VisibleAccounts().Where(user => userIds.Contains(user.Id))
            .Select(user => new { user.Id, Name = string.IsNullOrEmpty(user.DisplayName) ? unnamed : user.DisplayName! })
            .ToDictionaryAsync(user => user.Id, user => user.Name, ct);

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

    private IQueryable<ApplicationUser> NamedAccounts() => VisibleAccounts()
        .Where(user => user.DisplayName != null && user.DisplayName != string.Empty);

    private IQueryable<ApplicationUser> VisibleAccounts() => context.Users.AsNoTracking()
        .Where(user => user.DeletedAtUtc == null && user.DeletionLeaseId == null);
}

/// <summary>Proyección del identificador y el nombre para resolver los autores de una consulta en lote.</summary>
internal sealed class UserDisplayNameRow
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
}
