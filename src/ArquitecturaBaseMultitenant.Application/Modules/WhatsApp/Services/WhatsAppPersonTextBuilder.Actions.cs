using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>La tarjeta de lo que preparó el Asistente y lo que se contesta cuando la persona toca un botón.</summary>
internal sealed partial class WhatsAppPersonTextBuilder
{
    // Con menos lugar que este para lo que escribió el Asistente, va solo la tarjeta.
    private const int MinAnswerBeside = 80;
    private const int MaxSummaryValue = 120;

    /// <summary>
    /// Con todo lo que se va a guardar a la vista, dos botones. Lo que exige pantalla o no entra en un mensaje con botones va resumido y con
    /// el enlace a la conversación, donde está la misma propuesta para revisarla y confirmarla.
    /// </summary>
    private WhatsAppPersonText Propose(string text, LinkedPersonProposal proposal, Guid conversationId, CultureProfile profile)
    {
        var card = Card(proposal, proposal.Lines, profile);
        if (proposal.State == LinkedPersonProposalState.Confirmable && card.Length <= MaxInteractiveBody)
        {
            var room = MaxInteractiveBody - card.Length - 2;
            var body = text.Length <= room || room >= MinAnswerBeside ? Cut(text, room) + "\n\n" + card : card;
            return new(body) { Buttons = [ConfirmTitle(proposal.Title, profile), WhatsAppTexts.Get("Person.Card.Change", profile)] };
        }
        var summary = Card(proposal, [.. proposal.Lines.Select(line => line with { Value = Shorten(line.Value), Before = line.Before is { } before ? Shorten(before) : null })], profile);
        return new(WhatsAppTexts.Format("Person.Card.Review", profile, Cut(text) + "\n\n" + Cut(summary), Assistant(conversationId)));

        static string Shorten(string value) => value.Length <= MaxSummaryValue ? value : value[..(MaxSummaryValue - 1)].TrimEnd() + "…";
    }

    internal async Task<WhatsAppPersonText> ActionAsync(WhatsAppChat chat, WhatsAppPersonActionAnswer answer, Guid? conversationId, CancellationToken ct)
    {
        var profile = await ProfileAsync(chat, ct);
        var title = answer.Title ?? string.Empty;
        var link = answer.Path is { } path ? origin.Absolute(FormattableString.Invariant($"{path}?tenant={tenant.RequiredTenantId:D}")) : Assistant(conversationId);
        return answer.Outcome switch
        {
            WhatsAppPersonOutcome.Saved => new(WhatsAppTexts.Format("Person.Action.Saved", profile,
                answer.Message ?? WhatsAppTexts.Format("Person.Action.Done", profile, title), link)),
            WhatsAppPersonOutcome.AlreadyDone => new(WhatsAppTexts.Format("Person.Action.AlreadyDone", profile, link)),
            WhatsAppPersonOutcome.OnScreen => new(WhatsAppTexts.Format("Person.Action.OnScreen", profile, link)),
            WhatsAppPersonOutcome.Replaced => new(WhatsAppTexts.Get("Person.Action.Replaced", profile)),
            WhatsAppPersonOutcome.Expired => new(WhatsAppTexts.Get("Person.Action.Expired", profile)),
            WhatsAppPersonOutcome.ActionChanged => new(WhatsAppTexts.Get("Person.Action.Changed", profile)),
            WhatsAppPersonOutcome.Forbidden => new(WhatsAppTexts.Format("Person.Action.Forbidden", profile, title)),
            WhatsAppPersonOutcome.Off => new(WhatsAppTexts.Get("Person.Action.Off", profile)),
            WhatsAppPersonOutcome.Rejected => new(WhatsAppTexts.Format("Person.Action.Rejected", profile, answer.Message ?? string.Empty)),
            WhatsAppPersonOutcome.Unconfirmed => new(WhatsAppTexts.Format("Person.Action.Unconfirmed", profile, link)),
            WhatsAppPersonOutcome.Late => new(WhatsAppTexts.Get("Person.Action.Late", profile)) { Buttons = [ConfirmTitle(title, profile)] },
            WhatsAppPersonOutcome.Change => new(WhatsAppTexts.Get("Person.Action.Change", profile)),
            WhatsAppPersonOutcome.Remind => new(WhatsAppTexts.Format("Person.Action.Remind", profile, ConfirmTitle(title, profile))),
            WhatsAppPersonOutcome.NotAllowed => new(WhatsAppTexts.Get("Person.Action.NotAllowed", profile)),
            WhatsAppPersonOutcome.Taken => new(WhatsAppTexts.Format("Person.Action.Taken", profile, link)),
            WhatsAppPersonOutcome.InApp => new(WhatsAppTexts.Format("Person.InApp", profile, link)),
            _ => throw new ArgumentOutOfRangeException(nameof(answer)),
        };
    }

    private static string Card(LinkedPersonProposal proposal, IReadOnlyList<LinkedPersonProposalLine> lines, CultureProfile profile)
    {
        var rows = new List<string> { proposal.Subject is { } subject ? $"*{proposal.Title}*\n{subject}" : $"*{proposal.Title}*" };
        rows.AddRange(lines.Select(line => line.Before is { } before
            ? WhatsAppTexts.Format("Person.Card.Changed", profile, line.Name, before, line.Value) : WhatsAppTexts.Format("Person.Card.Line", profile, line.Name, line.Value)));
        var card = string.Join('\n', rows);
        return string.IsNullOrWhiteSpace(proposal.Effect) ? card : card + "\n\n" + proposal.Effect;
    }

    // WhatsApp no deja pasar de veinte letras: un verbo cortado por la mitad no dice qué se confirma.
    private static string ConfirmTitle(string title, CultureProfile profile) =>
        title.Length is > 0 and <= WhatsAppPersonReplyWriter.MaxButtonTitle ? title : WhatsAppTexts.Get("Person.Card.Confirm", profile);
}
