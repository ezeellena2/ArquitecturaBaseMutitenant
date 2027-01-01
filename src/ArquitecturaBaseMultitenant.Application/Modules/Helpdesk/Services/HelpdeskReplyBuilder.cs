using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Respuestas propias en la app o compartidas con una integración autorizada, sin emitir acuse.</summary>
internal sealed class HelpdeskReplyBuilder(HelpdeskAccessGuard access, IHelpdeskMessageReader messages, IHelpdeskReplyReader replies)
{
    private const int Limit = IHelpdeskReplyReader.MaxReplies;

    internal const string Personal = "my_helpdesk_messages";
    internal const string Technical = "org_helpdesk_request";

    internal static ReadCapability OrganizationRead { get; } = new(Technical, 1, Access.Business,
        [Permissions.Helpdesk.ReadAll], HelpdeskFeature.Key, [new("id", "uuid", true)])
    {
        Exposure = CapabilityExposure.Organization
            .Without(CapabilityChannel.Assistant, "La persona consulta las respuestas de sus propios pedidos.")
            .Without(CapabilityChannel.WhatsApp, "La credencial técnica solo se admite por MCP."),
        ExternalText = ["items[].text"],
        Routes = ["GET api/organization/helpdesk/requests/{id}/messages"],
        Screen = "business.helpdesk.detail",
    };

    internal static ReadCapability Read { get; } = new(Personal, 1, Access.Business,
        [Permissions.Helpdesk.Request], HelpdeskFeature.Key, [new("id", "uuid", true)])
    {
        Exposure = CapabilityExposure.Person.Without(CapabilityChannel.WhatsApp, "La consulta por WhatsApp requiere la vinculación y la autorización del canal de la etapa E2."),
        ExternalText = ["items[].text"],
        Routes = ["GET api/organization/helpdesk/requests/{id}/messages"],
        Screen = "business.helpdesk.detail",
    };

    internal async Task<Result<CapabilityData>> BuildAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        var actor = await access.CheckRequesterAsync(ct);
        if (actor.IsFailure) return actor.Error;
        var member = actor.Value;
        var id = arguments.Id("id")!.Value;
        var thread = await messages.ScopeAsync(id, member, ct);
        if (thread is null || !member.Policy.IsOwn(thread.Scope)) return HelpdeskRequestErrors.NotFound;

        var rows = await replies.LatestAsync(id, Limit, ct);
        var latest = await messages.ScopeAsync(id, member, ct);
        var current = await access.CheckRequesterAsync(ct);
        if (current.IsFailure || !member.SamePeriod(current.Value) || latest is null || latest != thread
            || !current.Value.Policy.IsOwn(latest.Scope)) return HelpdeskRequestErrors.NotFound;

        var page = Project(id, thread, rows);
        return CapabilityValue.Of(page, new(page, [])
        {
            Recheck = CapabilityReadCheck.For<HelpdeskReadSource>(Read, arguments,
                data => data is CapabilityValue<HelpdeskReplyPage> result && page.SameContent(result.Value)),
        });
    }

    internal async Task<Result<CapabilityData>> ForOrganizationAsync(CapabilityArguments arguments, CancellationToken ct)
    {
        var actor = await access.CheckReadAsync(all: true, allowIntegration: true, ct);
        if (actor.IsFailure) return actor.Error;
        if (actor.Value.CredentialId is null) return HelpdeskAccessGuard.Forbidden;
        var id = arguments.Id("id")!.Value;
        var thread = await replies.SharedScopeAsync(id, ct);
        if (thread is null || thread.Scope.Visibility != HelpdeskVisibility.Shared
            || thread.Scope.Status == HelpdeskRequestStatus.Deleted || !actor.Value.Policy.CanRead(thread.Scope))
            return HelpdeskRequestErrors.NotFound;

        var rows = await replies.LatestAsync(id, Limit, ct);
        var latest = await replies.SharedScopeAsync(id, ct);
        var current = await access.CheckReadAsync(all: true, allowIntegration: true, ct);
        if (current.IsFailure || !actor.Value.SameActor(current.Value) || latest != thread
            || !current.Value.Policy.CanRead(thread.Scope)) return HelpdeskRequestErrors.NotFound;
        return CapabilityValue.Of(Project(id, thread, rows));
    }

    private static HelpdeskReplyPage Project(Guid id, HelpdeskThreadScopeRow thread, IReadOnlyList<HelpdeskMessageRow> rows)
    {
        var items = rows.Where(row => row.AuthorId is null
                && row.Item is { FromSupport: true, DeliveryState: HelpdeskDeliveryState.Delivered }
                && !string.IsNullOrWhiteSpace(row.Item.Text))
            .Take(Limit).Select(row => new HelpdeskReply(row.Item.Text, row.Item.CreatedAtUtc, row.Item.EditedAtUtc)).ToArray();
        return new HelpdeskReplyPage(ReturnUrls.Request(id), items) { Thread = thread };
    }
}
