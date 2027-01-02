using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Arma las bandejas para quien las mira: nombres de quien tomó y de los empleados, «Mío», el número que la recibió y los
/// conteos (CC15: la bandeja entera; 0 en la que la persona no puede ver). En Plataforma, la cuenta del número va solo a
/// quien puede ver cuentas.
/// </summary>
internal sealed class WhatsAppConversationResponseBuilder(IWhatsAppConversationReader reader, IUserDisplayNameReader names, ICurrentUser user,
    IPermissionService permissions, IPlatformPermissionService platformPermissions, IUserLookup accounts, WhatsAppTemplateResponseBuilder templates,
    WhatsAppConversationContentBuilder content, TimeProvider clock)
{
    internal async Task<WhatsAppConversationListResponse> ListAsync(WhatsAppInbox? inbox, WhatsAppConversationListRequest request, CancellationToken ct)
    {
        var page = await reader.ListAsync(inbox, request, Me, ct);
        return new(page.WithItems(await RowsAsync(page.Items, ct)),
            await CountsAsync(inbox, ct));
    }

    internal async Task<WhatsAppConversationRowResponse?> RowAsync(WhatsAppInbox? inbox, Guid id, CancellationToken ct) =>
        await reader.FindAsync(inbox, id, ct) is { } row ? (await RowsAsync([row], ct))[0] : null;

    internal async Task<Result<WhatsAppConversationRowResponse>> RowOrNotFoundAsync(WhatsAppInbox? inbox, Guid id, CancellationToken ct) =>
        await RowAsync(inbox, id, ct) is { } row ? row : WhatsAppErrors.ConversationNotFound;

    /// <summary>La conversación y sus mensajes: la página 1 trae los más recientes (CC15).</summary>
    internal async Task<WhatsAppConversationResponse?> ConversationAsync(WhatsAppInbox? inbox, Guid id, PagedRequest request, CancellationToken ct)
    {
        if (await RowAsync(inbox, id, ct) is not { } row) return null;
        var messages = await content.PageAsync(inbox, id, WithFailureTexts(await reader.ListMessagesAsync(inbox, id, request, ct)), ct);
        return new(row, messages);
    }

    internal async Task<Result<WhatsAppConversationResponse>> ConversationOrNotFoundAsync(WhatsAppInbox? inbox, Guid id, PagedRequest request, CancellationToken ct) =>
        await ConversationAsync(inbox, id, request, ct) is { } conversation ? conversation : WhatsAppErrors.ConversationNotFound;

    /// <summary>Un mensaje de la conversación como lo muestra la bandeja, con el texto de su motivo; null si es de otra.</summary>
    internal async Task<WhatsAppChatMessageResponse?> MessageAsync(WhatsAppInbox? inbox, Guid id, Guid messageId, CancellationToken ct) =>
        await reader.FindMessageAsync(inbox, id, messageId, ct) is { } message
            ? await content.MessageAsync(inbox, id, WithFailure(message), ct)
            : null;

    internal async Task<Result<WhatsAppChatMessageResponse>> MessageOrNotFoundAsync(WhatsAppInbox? inbox, Guid id, Guid messageId, CancellationToken ct) =>
        await MessageAsync(inbox, id, messageId, ct) is { } message ? message : WhatsAppErrors.ConversationNotFound;

    internal static WhatsAppChatMessageResponse Response(WhatsAppChatMessageBase message) => new(message.Id, message.Kind, message.Direction,
        message.AuthorName, message.Text, message.MediaKind, message.Status, FailureText(message.FailureReason), message.CreatedAtUtc)
    {
        SentFromPhone = message.SentFromPhone,
    };

    /// <summary>
    /// El motivo de lo que no salió, con su texto para quien lo lee: el envío guarda el código (`WhatsApp.Send.*`), como el
    /// motivo de rechazo de una plantilla. Una tanda de difusión que no pudo salir guarda el código de su error (la plantilla
    /// dejó de servir, sin medio de pago) y muestra el texto de ese error. Un código que no tiene texto dice que no se sabe por qué.
    /// </summary>
    internal static string? FailureText(string? code) => code is null ? null
        : WhatsAppTexts.Find("Send.Failure." + code.Replace("WhatsApp.Send.", "", StringComparison.Ordinal))
            ?? WhatsAppTexts.Find(code) ?? WhatsAppTexts.Get("Send.Failure.Other");

    internal static PagedResult<WhatsAppChatMessageResponse> WithFailureTexts(PagedResult<WhatsAppChatMessageResponse> page) =>
        page.Map(WithFailure);

    /// <summary>
    /// El texto del motivo y si se puede ofrecer mandarlo otra vez (KAN-883): un texto escrito por una persona que WhatsApp no llegó a
    /// tomar. Lo «Sin confirmar» nunca entra, porque pudo haber salido.
    /// </summary>
    private static WhatsAppChatMessageResponse WithFailure(WhatsAppChatMessageResponse message) => message with
    {
        FailureReason = FailureText(message.FailureReason),
        CanRetry = message is
        {
            Kind: WhatsAppChatMessageKind.Text, Direction: WhatsAppMessageDirection.Outbound, Author: not null, SentFromPhone: false,
            Status: WhatsAppChatMessageStatus.Failed, FailureReason: WhatsAppSendFailures.Unavailable or WhatsAppSendFailures.RateLimited,
        },
    };

    /// <summary>
    /// Las personas a las que se puede pasar el chat, con los que ya tienen tomados en la bandeja: los integrantes distintos
    /// de su equipo o, sin equipo, de todos los equipos de la bandeja, que en la organización quedan acotados por sus miembros
    /// activos (en Plataforma, por los operadores). Se buscan y paginan acá, en memoria, sin distinguir acentos ni mayúsculas.
    /// </summary>
    internal async Task<PagedResult<WhatsAppTransferPersonResponse>> PeopleAsync(WhatsAppInbox? inbox,
        IReadOnlyDictionary<Guid, WhatsAppTeamResponseBuilder.TeamPerson> people, PagedRequest request, CancellationToken ct)
    {
        var taken = await reader.ListTakenCountsAsync(inbox, [.. people.Values.Select(person => person.UserId).Distinct()], ct);
        var search = request.Search?.Trim();
        var matches = people.Where(pair => string.IsNullOrEmpty(search) || CultureInfo.InvariantCulture.CompareInfo.IndexOf(pair.Value.Name, search,
                CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)
            .OrderBy(pair => pair.Value.Name, StringComparer.CurrentCulture).ThenBy(pair => pair.Key).ToArray();
        return PagedResult.Slice(matches, request)
            .Map(pair => new WhatsAppTransferPersonResponse(pair.Key, pair.Value.Name, taken.GetValueOrDefault(pair.Value.UserId)));
    }

    /// <summary>Los sin tomar de cada bandeja que la persona puede ver; null en la otra (CC09).</summary>
    internal async Task<WhatsAppUntakenResponse> UntakenAsync(CancellationToken ct) => new(
        await permissions.HasPermissionAsync(Me, Permissions.WhatsApp.Customers, ct) ? await reader.CountAsync(WhatsAppInbox.Customers, true, ct) : null,
        await permissions.HasPermissionAsync(Me, Permissions.WhatsApp.Internal, ct) ? await reader.CountAsync(WhatsAppInbox.Internal, true, ct) : null);

    /// <summary>El nombre de una cuenta (quien tomó el chat o quien escribe); null si la cuenta ya no lo muestra.</summary>
    internal async Task<string?> NameAsync(Guid userId, CancellationToken ct) => (await names.FindAsync([userId], ct)).GetValueOrDefault(userId);

    private Guid Me => user.UserId ?? throw new InvalidOperationException("An authenticated user is required.");

    /// <summary>
    /// Las plantillas que se pueden mandar en la conversación: aprobadas en la cuenta del número; Marketing solo a un contacto
    /// que acepta promociones (en Internos y en Plataforma, solo Utility). Con el costo de un mensaje al país del número.
    /// </summary>
    internal async Task<PagedResult<WhatsAppTemplateOptionResponse>?> TemplateOptionsAsync(WhatsAppInbox? inbox, Guid id,
        WhatsAppTemplateOptionListRequest request, CancellationToken ct) =>
        await reader.FindAsync(inbox, id, ct) is { } row ? await templates.ConversationOptionsAsync(row, request, ct) : null;

    internal async Task<Result<PagedResult<WhatsAppTemplateOptionResponse>>> TemplateOptionsOrNotFoundAsync(WhatsAppInbox? inbox, Guid id,
        WhatsAppTemplateOptionListRequest request, CancellationToken ct) =>
        await TemplateOptionsAsync(inbox, id, request, ct) is { } page ? page : WhatsAppErrors.ConversationNotFound;

    private async Task<WhatsAppConversationCountsResponse> CountsAsync(WhatsAppInbox? inbox, CancellationToken ct)
    {
        if (inbox is not { } box) return new(await reader.CountAsync(null, false, ct), 0, await reader.CountAsync(null, true, ct));
        var customers = await permissions.HasPermissionAsync(Me, Permissions.WhatsApp.Customers, ct)
            ? await reader.CountAsync(WhatsAppInbox.Customers, false, ct) : 0;
        var internals = await permissions.HasPermissionAsync(Me, Permissions.WhatsApp.Internal, ct)
            ? await reader.CountAsync(WhatsAppInbox.Internal, false, ct) : 0;
        return new(customers, internals, await reader.CountAsync(box, true, ct));
    }

    private async Task<IReadOnlyList<WhatsAppConversationRowResponse>> RowsAsync(IReadOnlyList<WhatsAppConversationRow> rows, CancellationToken ct)
    {
        var people = await names.FindAsync([.. rows.SelectMany(row => new[] { row.AssigneeUserId, row.MemberUserId }).OfType<Guid>().Distinct()], ct);
        var showAccounts = rows.Any(row => row.Inbox is null) && await platformPermissions.HasPermissionAsync(Me, PlatformPermissions.Accounts.Read, ct);
        // Las cuentas de todos los números de la página, en una sola consulta.
        var owners = showAccounts
            ? await accounts.FindVerifiedUserIdsAsync(LoginMethodType.Phone, [.. rows.Select(row => row.WaId)], ct)
            : null;
        var labels = rows.Any(row => row.Inbox is not null) ? await content.CurrentAsync(rows, ct) : null;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var result = new List<WhatsAppConversationRowResponse>(rows.Count);
        foreach (var row in rows)
        {
            Guid? accountId = owners is not null && owners.TryGetValue(row.WaId, out var owner) ? owner : null;
            var assignee = row.AssigneeUserId is { } taker
                ? new WhatsAppReferenceResponse(row.Inbox is null ? taker : row.AssigneeMemberId ?? taker, people.GetValueOrDefault(taker) ?? string.Empty)
                : null;
            var contactName = row.MemberUserId is { } member ? people.GetValueOrDefault(member) : row.ContactName;
            var window = row.LastInboundAtUtc + WhatsAppChatBase.Window;
            var channelStatus = WhatsAppChannel.ResolveStatus(row.ChannelStatus, row.ChannelRestrictedUntilUtc, row.ChannelIsPermanentlyRestricted, nowUtc);
            result.Add(new WhatsAppConversationRowResponse(row.Id, row.Inbox, row.ContactId, contactName, row.WaId, row.Tags,
                row.LastMessagePreview, row.LastMessageAtUtc, row.AwaitingReply, row.TeamId is { } team ? new(team, row.TeamName ?? string.Empty) : null,
                assignee, row.LinkedToAccount, window > nowUtc ? window : null, channelStatus == WhatsAppNumberStatus.Disconnected, accountId,
                row.Version, new WhatsAppConversationChannelResponse(row.ChannelId, row.ChannelNumber ?? string.Empty, channelStatus),
                row.AssigneeUserId == Me)
            {
                LastForm = row.LastForm,
                AssistantName = labels?.GetValueOrDefault(row.Id),
                AttentionMode = row.AttentionMode,
                Pinned = row.Pinned,
                NeedsPerson = row.NeedsPersonAtUtc is { } atUtc && row.NeedsPersonReason is { } reason
                    ? new WhatsAppNeedsPersonResponse(atUtc, reason.ToString()) { Limit = row.NeedsPersonReplyLimit } : null,
            });
        }
        return result;
    }
}
