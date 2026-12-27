using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Junta quién pudo empezar a recibir avisos con lo que guarda la transacción. Sale de las filas rastreadas, como las etiquetas de la
/// caché (ADR 0052): ningún servicio tiene que acordarse de avisarlo, y un camino nuevo que active a alguien queda cubierto solo. Mira cada
/// guardado y no solo el último, porque Identity guarda en el medio. <see cref="UnitOfWork"/> se lo pasa a los módulos antes de confirmar.
/// </summary>
internal sealed class NoticeRecipientCollector(ITenantContext tenant) : BeforeSaveInterceptor
{
    private readonly HashSet<Guid> _users = [];
    private readonly HashSet<Guid> _organizations = [];
    private readonly HashSet<Guid> _roleOrganizations = [];
    private readonly HashSet<Guid> _created = [];
    private bool _support;

    /// <summary>Lo de otra transacción no cuenta para la que empieza.</summary>
    internal void Clear()
    {
        _users.Clear();
        _organizations.Clear();
        _roleOrganizations.Clear();
        _created.Clear();
        _support = false;
    }

    /// <summary>Lo que juntó, o null si nadie pudo empezar a recibirlos.</summary>
    internal NoticeRecipientChange? Take()
    {
        if (_users.Count == 0 && _organizations.Count == 0 && _roleOrganizations.Count == 0 && !_support) return null;
        var change = new NoticeRecipientChange([.. _users], [.. _organizations], _support, [.. _roleOrganizations]);
        Clear();
        return change;
    }

    protected override void BeforeSave(DbContext context)
    {
        var entries = context.ChangeTracker.Entries().ToArray();
        var changed = entries.Where(entry => entry.State is EntityState.Added or EntityState.Modified).ToArray();
        foreach (var entry in changed.Where(entry => entry.State == EntityState.Added))
        {
            if (entry.Entity is ApplicationUser user) _created.Add(user.Id);
            else if (entry.Entity is Tenant organization) _created.Add(organization.Id);
        }

        foreach (var entry in changed) Collect(entry, entries);
    }

    private void Collect(EntityEntry entry, EntityEntry[] entries)
    {
        switch (entry.Entity)
        {
            case LoginMethod method when VerifiesEmail(entry, method) && !_created.Contains(method.UserId):
                _users.Add(method.UserId);
                break;
            // Hay avisos que van solo al correo principal: a quien verificó otro le llegan recién cuando pasa a ser ese.
            case ApplicationUser user when entry.State == EntityState.Modified
                && (user.BecameActive || user.GainedPrimaryEmail && !_created.Contains(user.Id)):
                _users.Add(user.Id);
                break;
            case Member member when Enters(entry, member) && !IsNewOrganization():
                _users.Add(member.UserId!.Value);
                break;
            case RoleAssignment assignment when IsOrganizationRole(entry, assignment) && !IsNewOrganization():
                CollectHolder(assignment.MemberId, entries);
                break;
            case Role { Scope: RoleScope.Organization } role when entry.State == EntityState.Modified
                && Gains(entry, nameof(Role.Permissions), role.Permissions):
                _roleOrganizations.Add(role.TenantId);
                break;
            // Un operador nace con su cuenta y todavía no está en ningún equipo: cuenta el permiso que suma después.
            case PlatformPermissionAssignment operatorGrant when entry.State == EntityState.Modified
                && Gains(entry, nameof(PlatformPermissionAssignment.Permissions), operatorGrant.Permissions):
                _users.Add(operatorGrant.UserId);
                break;
            case Tenant organization when Returns(entry, organization):
                _organizations.Add(organization.Id);
                break;
            case PlatformSettings settings when settings.SupportEmail is not null && Changes(entry, nameof(PlatformSettings.SupportEmail)):
                _support = true;
                break;
        }
    }

    // El rol vale desde que la persona entró. Quien todavía no aceptó lo recibe con su membresía.
    private void CollectHolder(Guid memberId, EntityEntry[] entries)
    {
        var holder = entries.Select(entry => entry.Entity).OfType<Member>().FirstOrDefault(member => member.Id == memberId);
        if (holder is { Status: MemberStatus.Active, UserId: { } userId }) _users.Add(userId);
        else if (holder is null && tenant.TenantId is { } organizationId) _organizations.Add(organizationId);
    }

    // Una cuenta o una organización que nace en esta transacción no tiene avisos esperando, y nadie más la ve todavía.
    private bool IsNewOrganization() => tenant.TenantId is { } organizationId && _created.Contains(organizationId);

    private static bool VerifiesEmail(EntityEntry entry, LoginMethod method) =>
        method is { Type: LoginMethodType.Email, VerifiedAtUtc: not null } && Changes(entry, nameof(LoginMethod.VerifiedAtUtc));

    private static bool Enters(EntityEntry entry, Member member) =>
        member is { Status: MemberStatus.Active, UserId: not null } && Changes(entry, nameof(Member.Status));

    private static bool IsOrganizationRole(EntityEntry entry, RoleAssignment assignment) =>
        entry.State == EntityState.Added && assignment.CompanyId is null;

    private static bool Returns(EntityEntry entry, Tenant organization) => organization.Status == TenantStatus.Active
        && entry.State == EntityState.Modified && entry.Property(nameof(Tenant.Status)).OriginalValue is TenantStatus.Suspended;

    // Perder un permiso no le da a nadie un aviso: solo cuenta el que se suma.
    private static bool Gains(EntityEntry entry, string property, IEnumerable<string> current) =>
        current.Except((IEnumerable<string>)entry.Property(property).OriginalValue!, StringComparer.Ordinal).Any();

    private static bool Changes(EntityEntry entry, string property) =>
        entry.State == EntityState.Added || !Equals(entry.Property(property).OriginalValue, entry.Property(property).CurrentValue);
}
