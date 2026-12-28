using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Identity;

/// <summary>Construye la lista de métodos de ingreso de la cuenta, con disponibilidad, contacto de respaldo y acciones permitidas para cada uno.</summary>
internal sealed class AccountLoginMethodsService(ICurrentUser currentUser, ILoginMethodReader methods,
    ITenantReader tenants, LoginMethodAvailabilityPolicy availability, IGoogleAvailability google,
    IPlatformSettingsReader settings, ILastTenantAdminGuard soleOwners, TimeProvider timeProvider,
    ILogger<AccountLoginMethodsService> logger) : IAccountLoginMethodsService
{
    public Task<Result<AccountLoginMethodsResponse>> ListAsync(CancellationToken ct) =>
        OperationLog.RunAsync<AccountLoginMethodsResponse>(logger, timeProvider, "ListAccountLoginMethods", async () =>
        {
            if (currentUser.UserId is not { } userId) return UserErrors.NotFound;
            var all = await methods.ListByUserIdAsync(userId, ct);
            var available = new List<LoginMethodRow>();
            foreach (var method in all)
                if (await availability.IsAvailableAsync(userId, method, ct)) available.Add(method);
            var rows = new List<AccountLoginMethodResponse>();
            foreach (var method in all.OrderByDescending(method => method.IsPrimary).ThenBy(method => method.Id))
            {
                var remaining = available.Where(value => value.Id != method.Id).ToArray();
                var backup = remaining.OrderByDescending(value => value.IsPrimary)
                    .ThenBy(value => value.ManagedByTenantId is not null).ThenBy(value => value.Id).FirstOrDefault();
                var isAvailable = available.Any(value => value.Id == method.Id);
                var canRemove = backup is not null && !(isAvailable && method.IsPersonalBackup
                    && remaining.All(value => !value.IsPersonalBackup));
                var organization = method.ManagedByTenantId is { } tenantId ? await tenants.FindByIdAsync(tenantId, ct) : null;
                rows.Add(new AccountLoginMethodResponse(method.Id, method.Type,
                    method.Type == LoginMethodType.Google ? method.ContactEmail?.Value : method.Value,
                    method.IsPrimary, method.VerifiedAtUtc is not null, method.ManagedByTenantId, organization?.Name,
                    canRemove, !method.IsPrimary && isAvailable,
                    backup is null ? null
                        : PersonalDataMask.LoginMethod(backup.Type, backup.Value, backup.ContactEmail?.Value)));
            }
            var platform = await settings.FindAsync(ct) ?? throw new InvalidOperationException("Platform settings have not been seeded.");
            var email = currentUser.Access is Access.Consumer or Access.Business
                ? await availability.FindExportEmailAsync(userId, all, ct) : null;
            return new AccountLoginMethodsResponse(rows, google.IsEnabled && !all.Any(method => method.Type == LoginMethodType.Google),
                !await availability.HasPersonalBackupAsync(userId, all, ct), platform.AccountDeletionGraceDays,
                await soleOwners.ListSoleOwnedOrganizationsAsync(userId, ct),
                email?.Type == LoginMethodType.Email ? Email.Create(email.Value).Value : email?.ContactEmail);
        });
}
