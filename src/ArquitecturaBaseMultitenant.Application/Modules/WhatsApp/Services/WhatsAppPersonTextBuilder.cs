using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Arma lo que le llega al teléfono y lo que queda a la vista en Internos, en el idioma de la cuenta y de la organización.</summary>
internal sealed partial class WhatsAppPersonTextBuilder(WhatsAppRecipientCultureResolver cultures, ITenantSettingsReader settings,
    ITenantContext tenant, IPublicOrigin origin, DisplayFormatter formatter, IWhatsAppConversationLinkRepository links)
{
    // Lo que no entra se corta en un renglón y sigue en la app, donde está la conversación entera.
    private const int MaxAnswerLength = 1500;
    private const int MaxInteractiveBody = 1024;

    /// <summary>Con <paramref name="waits"/> nadie más le contesta ahora, así que su pregunta queda esperando el permiso.</summary>
    internal async Task<WhatsAppPersonText> ConsentAsync(WhatsAppChat chat, bool pendingTerms, bool waits, CancellationToken ct)
    {
        var profile = await ProfileAsync(chat, ct);
        // Con espacio Personal el permiso vive en el vínculo del chat. Quien entró por una invitación lo permite desde Mi cuenta.
        var path = await links.GetByChatAsync(chat.Id, ct) is { } link && link.AccountId == chat.MemberUserId
            ? FormattableString.Invariant($"{ReturnUrls.PersonalAssistantWhatsAppPath}?chat={link.Id:D}")
            : FormattableString.Invariant($"{ReturnUrls.OrganizationAssistantWhatsAppPath}?tenant={tenant.RequiredTenantId:D}");
        // Al entrar, la app pide primero los términos y después abre esa pantalla.
        if (pendingTerms) return new(WhatsAppTexts.Format("Person.TermsPhone", profile, origin.Absolute(path)), WhatsAppTexts.Get("Person.Terms", profile));
        var name = await OrganizationAsync(ct);
        return new(WhatsAppTexts.Format(waits ? "Person.ConsentPhone" : "Person.ConsentPhoneAnswered", profile, name, origin.Absolute(path)), WhatsAppTexts.Format("Person.Consent", profile, name));
    }

    internal async Task<WhatsAppPersonText> AttendedAsync(WhatsAppChat chat, CancellationToken ct)
    {
        var profile = await ProfileAsync(chat, ct);
        return new(WhatsAppTexts.Format("Person.AttendedPhone", profile, Assistant(null)), WhatsAppTexts.Get("Person.Attended", profile));
    }

    internal async Task<WhatsAppPersonText> AnswerAsync(WhatsAppChat chat, LinkedPersonAnswer answer, Guid conversationId, CancellationToken ct)
    {
        var profile = await ProfileAsync(chat, ct);
        // WhatsApp marca la negrita con un asterisco y no tiene títulos.
        var text = Heading().Replace(Bold().Replace(answer.Text!.Trim(), "*$1*"), string.Empty);
        if (answer.Proposal is { IsPrivate: true } hidden)
            return new(hidden.State == LinkedPersonProposalState.Closed ? WhatsAppTexts.Format("Person.InApp", profile, Assistant(conversationId))
                : WhatsAppTexts.Format("Person.Card.Review", profile, hidden.Effect ?? string.Empty, Assistant(conversationId)));
        if (answer.Proposal is { State: not LinkedPersonProposalState.Closed } proposal) return Propose(text, proposal, conversationId, profile);
        if (answer.Choices.Count > 0) return Offer(Cut(text), answer.Choices);
        return new(WhatsAppTexts.Format("Person.AnswerLink", profile, Cut(text), Assistant(conversationId)));
    }

    /// <summary>Lo que no entra en botones ni en una lista va escrito: se elige con el número o con el nombre.</summary>
    internal static WhatsAppPersonText Offer(string question, IReadOnlyList<LinkedPersonChoice> choices) =>
        question.Length <= MaxInteractiveBody && choices.Count <= WhatsAppFeature.MaxMenuOptions ? new(question) { Choices = choices }
            : new(question + "\n\n" + string.Join('\n', choices.Select((choice, index) => FormattableString.Invariant($"{index + 1}. {choice.Label}"))));

    internal async Task<WhatsAppPersonText> OutcomeAsync(WhatsAppChat chat, WhatsAppPersonOutcome outcome, Guid? conversationId, Error? limit, CancellationToken ct)
    {
        var profile = await ProfileAsync(chat, ct);
        return new(outcome switch
        {
            WhatsAppPersonOutcome.InApp => WhatsAppTexts.Format("Person.InApp", profile, Assistant(conversationId)),
            WhatsAppPersonOutcome.Revoked => WhatsAppTexts.Get("Person.Revoked", profile),
            WhatsAppPersonOutcome.Changed => WhatsAppTexts.Get("Person.Changed", profile),
            WhatsAppPersonOutcome.DailyLimit => await DailyLimitAsync(limit!, profile, ct),
            WhatsAppPersonOutcome.MonthlyLimit => WhatsAppTexts.Format("Person.MonthlyLimit", profile, await OrganizationAsync(ct)),
            _ => WhatsAppTexts.Get("Person.Failed", profile),
        });
    }

    /// <summary>Lo que ve quien atiende Internos, en el idioma de la organización.</summary>
    internal async Task<string> PrivateReplyAsync(CancellationToken ct) =>
        WhatsAppTexts.Get("Person.PrivateReply", (await settings.FindCurrentAsync(ct))?.DefaultCulture ?? "es");

    /// <summary>Lo mismo que dice el asistente cuando alguien pide hablar con una persona.</summary>
    internal async Task<string> PassAsync(WhatsAppChat chat, CancellationToken ct) => WhatsAppTexts.Get("Menu.Handoff", await ProfileAsync(chat, ct));

    internal async Task<string> ListButtonAsync(WhatsAppChat chat, CancellationToken ct) => WhatsAppTexts.Get("Person.ListButton", await ProfileAsync(chat, ct));

    /// <summary>Los títulos de un botón o una fila no se pueden repetir: si al cortarlos se parecen, llevan su número.</summary>
    internal static string[] Titles(IReadOnlyList<LinkedPersonChoice> choices, int length)
    {
        var titles = choices.Select(choice => Trim(choice.Label, length)).ToArray();
        return titles.Distinct(StringComparer.OrdinalIgnoreCase).Count() == titles.Length ? titles
            : [.. choices.Select((choice, index) => Trim(FormattableString.Invariant($"{index + 1}. {choice.Label}"), length))];

        static string Trim(string value, int max) => value.Length <= max ? value : value[..(max - 1)].TrimEnd() + "…";
    }

    private async Task<string> DailyLimitAsync(Error limit, CultureProfile profile, CancellationToken ct)
    {
        var resetAtUtc = (DateTime)limit.Metadata![LinkedPersonErrors.ResetAtKey]!;
        var zone = (await settings.FindCurrentAsync(ct))?.DefaultTimeZoneId ?? TimeZoneInfo.Utc.Id;
        var context = await formatter.CreateAsync(profile.Entry.Code, zone, ct);
        return WhatsAppTexts.Format("Person.DailyLimit", profile, limit.Metadata[LinkedPersonErrors.LimitKey]!, await OrganizationAsync(ct),
            formatter.FormatDate(resetAtUtc, context), formatter.FormatTime(resetAtUtc, context));
    }

    private Task<CultureProfile> ProfileAsync(WhatsAppChat chat, CancellationToken ct) =>
        cultures.ResolveProfileAsync(chat.Inbox, chat.MemberUserId, chat.WaId, ct);

    private async Task<string> OrganizationAsync(CancellationToken ct) => (await settings.FindCurrentAsync(ct))?.TenantName ?? string.Empty;

    private string Assistant(Guid? conversationId) => origin.Absolute(FormattableString.Invariant($"{ReturnUrls.OrganizationAssistantPath}?tenant={tenant.RequiredTenantId:D}")
        + (conversationId is { } id ? FormattableString.Invariant($"&conversation={id:D}") : string.Empty));

    private static string Cut(string text, int max = MaxAnswerLength)
    {
        if (text.Length <= max) return text;
        var line = text.LastIndexOf('\n', max - 3);
        return text[..(line > max / 2 ? line : max - 3)].TrimEnd() + "\n…";
    }

    [GeneratedRegex(@"\*\*(.+?)\*\*", RegexOptions.CultureInvariant)]
    private static partial Regex Bold();

    [GeneratedRegex(@"^\s{0,3}#{1,6}\s+", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex Heading();
}
