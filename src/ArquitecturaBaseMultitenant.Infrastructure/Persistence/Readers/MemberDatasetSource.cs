using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Reports;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>
/// El dataset <c>members@1</c> (ADR 0074, pilar 2): los miembros que lista la pantalla de usuarios (sin los quitados ni las
/// invitaciones que ya no están pendientes), una fila por cada rol asignado, con la empresa de esa asignación (vacía si el rol
/// es de toda la organización). «Cantidad» cuenta miembros distintos, así quien tiene dos roles no cuenta dos veces.
/// </summary>
internal sealed class MemberDatasetSource(ApplicationDbContext context, ITenantContext tenantContext, IUserDisplayNameReader people)
    : ReportDatasetQuery<MemberDatasetSource.Row>, IReportDatasetSource
{
    internal static readonly ReportDatasetDefinition Members = new()
    {
        Key = "members",
        Version = 1,
        Access = Access.Business,
        Permissions = [Permissions.Users.Read],
        Exposure = CapabilityExposure.Organization,
        Routes = ["GET api/users/paged"],
        Screen = "business.users",
        CompanyDimension = "company",
        SubjectDimension = "person",
        Dimensions =
        [
            ReportDimension.Choice("status", ReportDimensionType.Enum),
            ReportDimension.Instant("joined_at"),
            ReportDimension.Choice("role", ReportDimensionType.Uuid),
            ReportDimension.Choice("company", ReportDimensionType.Uuid),
            ReportDimension.Choice("person", ReportDimensionType.Uuid),
        ],
        Metrics = [new ReportMetric("count", ReportMetricKind.CountDistinct, Of: "member")],
    };

    public IReadOnlyList<ReportDatasetDefinition> Datasets { get; } = [Members];

    public override string DatasetId => Members.Id;

    protected override IReadOnlyDictionary<string, LambdaExpression> Fields { get; } = new Dictionary<string, LambdaExpression>
    {
        ["member"] = Field(row => row.MemberId),
        ["status"] = Field(row => row.Status),
        ["joined_at"] = Field(row => row.JoinedAtUtc),
        ["role"] = Field(row => row.RoleId),
        ["company"] = Field(row => row.CompanyId),
        ["person"] = Field(row => row.UserId),
    };

    protected override IQueryable<Row> Query()
    {
        var tenantId = tenantContext.RequiredTenantId;
        return from member in context.Members.AsNoTracking()
               where member.TenantId == tenantId && member.Status != MemberStatus.Removed
                   && (member.Status != MemberStatus.Invited || context.Invitations.Any(invitation => invitation.TenantId == tenantId
                       && invitation.MemberId == member.Id && invitation.Status == InvitationStatus.Pending))
               from assignment in context.RoleAssignments.AsNoTracking()
                   .Where(assignment => assignment.TenantId == tenantId && assignment.MemberId == member.Id).DefaultIfEmpty()
               select new Row
               {
                   MemberId = member.Id,
                   UserId = member.UserId,
                   Status = member.Status,
                   JoinedAtUtc = member.JoinedAtUtc,
                   RoleId = assignment == null ? null : assignment.RoleId,
                   CompanyId = assignment == null ? null : assignment.CompanyId,
               };
    }

    // El rol de sistema con su nombre en el idioma de quien mira («Dueño»); los propios, como los eligió la organización.
    protected override async Task<IReadOnlyDictionary<Guid, string>?> NamesAsync(string dimension, IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken) => dimension switch
        {
            "role" => await context.Roles.AsNoTracking().Where(role => role.TenantId == tenantContext.RequiredTenantId && ids.Contains(role.Id))
                .ToDictionaryAsync(role => role.Id, role => Application.Resources.RoleTexts.Name(role.Name), cancellationToken),
            "company" => await context.Companies.AsNoTracking().Where(company => company.TenantId == tenantContext.RequiredTenantId && ids.Contains(company.Id))
                .ToDictionaryAsync(company => company.Id, company => company.Name, cancellationToken),
            "person" => await people.FindLabelsAsync(ids, cancellationToken),
            _ => null,
        };

    /// <summary>Un miembro con uno de sus roles.</summary>
    internal sealed class Row
    {
        public Guid MemberId { get; init; }
        public Guid? UserId { get; init; }
        public MemberStatus Status { get; init; }
        public DateTime? JoinedAtUtc { get; init; }
        public Guid? RoleId { get; init; }
        public Guid? CompanyId { get; init; }
    }
}
