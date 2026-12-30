using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Lectura personal de las respuestas, sin emitir comprobante de lectura.</summary>
internal sealed class HelpdeskReplyBuilder(HelpdeskAccessGuard access, IHelpdeskMessageReader messages, IHelpdeskReplyReader replies)
{
    private const int Limit = IHelpdeskReplyReader.MaxReplies;

    internal static ReadCapability Read { get; } = new("my_helpdesk_messages", 1, Access.Business,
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

        var items = rows.Where(row => row.AuthorId is null
                && row.Item is { FromSupport: true, DeliveryState: HelpdeskDeliveryState.Delivered }
                && !string.IsNullOrWhiteSpace(row.Item.Text))
            .Take(Limit).Select(row => new HelpdeskReply(row.Item.Text, row.Item.CreatedAtUtc, row.Item.EditedAtUtc)).ToArray();
        var page = new HelpdeskReplyPage(ReturnUrls.Request(id), items) { Thread = thread };
        return CapabilityValue.Of(page, new(page, [])
        {
            Recheck = CapabilityReadCheck.For<HelpdeskReadSource>(Read, arguments,
                data => data is CapabilityValue<HelpdeskReplyPage> result && page.SameContent(result.Value)),
        });
    }
}
