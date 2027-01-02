using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>El turno solo propone. La revisión vuelve a comprobar el período y nunca incorpora datos de otros pedidos.</summary>
internal sealed partial class HelpdeskActionSource
{
    private async Task<Result<AssistantActionResolution>> ResolveChatAsync(AssistantActionResolution resolution, CancellationToken ct)
    {
        var review = await ReviewChatAsync(resolution, ct);
        if (review.IsFailure) return review.Error;
        return resolution with { NeedsScreen = review.Value.NeedsScreen, References = review.Value.References };
    }

    private async Task<Result<AssistantActionReview>> ReviewChatAsync(AssistantActionResolution resolution, CancellationToken ct)
    {
        if (resolution.Action.Key != Chat.Key || resolution.TargetId is not null || resolution.BaseVersion is not null
            || resolution.CompanyId is not null || resolution.Values.Count != Chat.Fields.Count)
            return RequestErrors.InvalidRequest;
        foreach (var field in Chat.Fields)
        {
            var input = resolution.Values.FirstOrDefault(value => value.Field == field.Name);
            if (input is not { Doubt: null, Resolved: { } value } || !field.Accepts(value)) return RequestErrors.InvalidRequest;
        }

        var prepared = await PrepareAsync(resolution, false, ct);
        if (prepared.IsFailure) return prepared.Error;
        var request = (CreateHelpdeskRequest)prepared.Value.Request;
        if (await ActivePeriodAsync(ct) is not { } period) return HelpdeskAccessGuard.Forbidden;

        var shortTitle = request.Title!.Length < HelpdeskSimilarRequest.MinimumTitleLength;
        var shared = request.Visibility == HelpdeskVisibility.Shared;
        var matches = shared && !shortTitle && (await similar.ListAsync(request.Title, ct)).Count > 0;
        if (await ActivePeriodAsync(ct) != period) return HelpdeskAccessGuard.Forbidden;
        var attachments = AssistantActionInputs.ResolvedOf(resolution, "attachments")!.Value.GetBoolean();
        var screen = !shared || shortTitle || matches || attachments || request.Description!.Length > AssistantActionLimits.TextLength;
        return new AssistantActionReview(null, ChatFields(request, attachments))
        {
            NeedsScreen = screen,
            IsPrivate = !shared,
            References = [new("membership", period, 1)],
            Effect = EffectKey(shared, matches, attachments) is { } key ? HelpdeskTexts.Get(key, CultureInfo.CurrentUICulture) : null,
        };
    }

    // La pantalla ya explica quién lo recibe y deja elegir los archivos. En WhatsApp lo dice el texto que va con la propuesta.
    private string? EffectKey(bool shared, bool matches, bool attachments)
    {
        var chat = actors.Actor?.Channel == CapabilityChannel.WhatsApp;
        if (chat && !shared) return "Proposal.ChatPrivate";
        if (matches) return "Proposal.Similar";
        if (!chat) return null;
        return attachments ? "Proposal.ChatAttachments" : "Proposal.ChatReceivers";
    }

    // El catálogo exige el módulo y el permiso. La membresía activa confiere Pedir ayuda incluso sin roles.
    private async Task<Guid?> ActivePeriodAsync(CancellationToken ct)
    {
        if (user is not { Access: Access.Business, UserId: { } id, IntegrationCredentialId: null }
            || tenant.TenantKind != TenantKind.Business || tenant.TenantId is not { } organization) return null;
        var member = await members.FindByUserIdAsync(id, ct);
        return member is { Status: MemberStatus.Active, UserStatus: UserStatus.Active, PeriodId: { } period }
            && period != Guid.Empty && member.UserId == id && member.TenantId == organization ? period : null;
    }

    private static AssistantActionValueView[] ChatFields(CreateHelpdeskRequest request, bool attachments)
    {
        var culture = CultureInfo.CurrentUICulture;
        var type = request.Type!.Value.ToString();
        var visibility = request.Visibility!.Value.ToString();
        string Name(string field) => HelpdeskTexts.Get("Proposal.Field." + field, culture);
        return
        [
            new("type", JsonSerializer.SerializeToElement(type), HelpdeskTexts.Get("Chat." + type, culture), null) { FieldName = Name("type") },
            new("title", JsonSerializer.SerializeToElement(request.Title), null, null) { FieldName = Name("title") },
            new("description", JsonSerializer.SerializeToElement(request.Description), null, null) { FieldName = Name("description") },
            new("visibility", JsonSerializer.SerializeToElement(visibility), HelpdeskTexts.Get("Chat." + visibility, culture), null) { FieldName = Name("visibility") },
            new("attachments", JsonSerializer.SerializeToElement(attachments),
                HelpdeskTexts.Get(attachments ? "Proposal.Yes" : "Proposal.No", culture), null) { FieldName = Name("attachments") },
        ];
    }
}
