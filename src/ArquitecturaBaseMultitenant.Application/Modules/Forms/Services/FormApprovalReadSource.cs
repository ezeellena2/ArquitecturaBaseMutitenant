using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Separa las decisiones de los roles actuales de las respuestas de la propia cuenta.</summary>
internal sealed class FormApprovalReadSource(IFormApprovalQueueService approvals, FormEntryAccessGuard access,
    IFormOwnSubmissionReader submissions) : IReadCapabilitySource
{
    public ResourceManager Texts => FormsTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new("my_approvals", 1, Access.Business, [Permissions.Forms.ApprovalsDecide], "forms",
            [CapabilityParameter.Page, CapabilityParameter.PageSize])
        {
            Exposure = CapabilityExposure.Person,
            Routes = ["GET api/organization/forms/pending", "GET api/organization/forms/{id}/approvals"],
            Screen = "business.forms",
        },
        new("my_submissions", 1, Access.Business, [Permissions.Forms.RecordsCreate], "forms",
            [CapabilityParameter.Page, CapabilityParameter.PageSize,
             new("state", "string", Values: FormRecordReadSource.VisibleStates)])
        {
            Exposure = CapabilityExposure.Person,
            Routes = ["POST api/organization/forms/{id}/own-records/search"],
            Screen = "business.forms",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        if (capability.Key == "my_approvals")
        {
            var result = await approvals.SummaryAsync(new FormApprovalPageRequest
            {
                Page = arguments.Page,
                PageSize = arguments.PageSize,
            }, ct);
            if (result.IsFailure) return result.Error;
            var page = result.Value;
            return CapabilityValue.Of(page, new(new
            {
                Items = page.Forms.Select(form => new { form.Name, form.Pending }).ToArray(),
                page.TotalForms,
                page.OldestNumber,
                page.OldestRequestedAtUtc,
                page.HasNext,
                Partial = page.HasNext || arguments.Page > 1,
            }, [])
            {
                Recheck = CapabilityReadCheck.For<FormApprovalReadSource>(capability, arguments,
                    data => data is CapabilityValue<FormApprovalSummary> current
                    && current.Value.TotalForms == page.TotalForms && current.Value.HasNext == page.HasNext
                    && current.Value.OldestTaskId == page.OldestTaskId && current.Value.OldestNumber == page.OldestNumber
                    && current.Value.OldestRequestedAtUtc == page.OldestRequestedAtUtc
                    && current.Value.Forms.Select(Group).SequenceEqual(page.Forms.Select(Group))),
            });

            static (Guid, string, int) Group(PendingFormApprovalsResponse form) => (form.Id, form.Name, form.Pending);
        }

        if (capability.Key != "my_submissions") throw Invariant.Broken("Unknown personal form read.");
        var member = await access.CheckMemberAsync(ct);
        if (member.IsFailure) return member.Error;
        var own = await submissions.ListAsync(member.Value, new FormOwnSubmissionRequest
        {
            Page = arguments.Page,
            PageSize = arguments.PageSize,
            State = arguments.EnumValue<FormRecordState>("state"),
        }, ct);
        return CapabilityValue.Of(own, new(new { own.Items, own.TotalCount, own.HasNext, Partial = own.HasNext }, [])
        {
            Recheck = CapabilityReadCheck.For<FormApprovalReadSource>(capability, arguments,
                data => data is CapabilityValue<PagedResult<FormOwnSubmissionRow>> current
                && current.Value.TotalCount == own.TotalCount && current.Value.Items.SequenceEqual(own.Items)),
        });
    }
}
