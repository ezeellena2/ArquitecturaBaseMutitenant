using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>El sobre pertenece a un único chat y mensaje. Cada pantalla reemplaza sus opciones por otras opacas.</summary>
internal static class HelpdeskChatPolicy
{
    private static string Purpose(Guid messageId) => $"support:v1:{messageId:N}:";

    internal static string Seal(IPayloadProtector protector, Guid messageId, HelpdeskChatDraft draft) =>
        protector.Protect(Purpose(messageId) + JsonSerializer.Serialize(draft), draft.ChatId);

    internal static HelpdeskChatDraft? Open(IPayloadProtector protector, Guid chatId, Guid messageId, string encrypted)
    {
        var payload = protector.TryUnprotect(encrypted, chatId);
        var prefix = Purpose(messageId);
        if (payload is null || !payload.StartsWith(prefix, StringComparison.Ordinal)) return null;
        try
        {
            var draft = JsonSerializer.Deserialize<HelpdeskChatDraft>(payload.AsSpan(prefix.Length));
            return draft?.ChatId == chatId ? draft : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static bool Owns(HelpdeskChatDraft draft, HelpdeskChatAccount? account) =>
        account is not null && account.UserId != Guid.Empty && account.MethodId != Guid.Empty
        && account.UserId == draft.UserId && account.MethodId == draft.MethodId
        && account.VerifiedAtUtc.Kind == DateTimeKind.Utc && account.VerifiedAtUtc == draft.VerifiedAtUtc
        && (draft.Organization is null || account.Organizations.Contains(draft.Organization));

    internal static int Limit(HelpdeskChatAccount account) =>
        Math.Clamp(account.MaxPhotos, HelpdeskSettingsLimits.MinCaptures, HelpdeskSettingsLimits.DefaultCaptures);

    internal static HelpdeskChatDraft Show(HelpdeskChatDraft draft, HelpdeskChatStep step, HelpdeskChatAccount account)
    {
        var choices = new List<HelpdeskChatChoice>();
        switch (step)
        {
            case HelpdeskChatStep.Organization:
                foreach (var org in account.Organizations) choices.Add(new(Token(), "Select", org));
                break;
            case HelpdeskChatStep.Type: Add("Problem", "Improvement"); break;
            case HelpdeskChatStep.Privacy: Add("Private", "Shared"); break;
            case HelpdeskChatStep.Photos: Add("Review"); break;
            case HelpdeskChatStep.Review: Add("Send", "Change"); break;
            case HelpdeskChatStep.Change:
                if (account.Organizations.Count > 1) Add("EditOrg");
                Add("EditType", "EditText", "EditPrivacy", "EditPhotos");
                break;
        }
        return draft with { Step = step, Choices = [.. choices] };

        static string Token() => $"sr:{Guid.NewGuid():N}";
        void Add(params string[] names)
        {
            foreach (var name in names) choices.Add(new(Token(), name));
        }
    }

    internal static HelpdeskChatDraft? Choose(HelpdeskChatDraft draft, HelpdeskChatAccount account, string token)
    {
        var choice = draft.Choices.FirstOrDefault(x => x.Token == token);
        return choice?.Action switch
        {
            "Select" when choice.Organization is { } selected && selected.TenantId != Guid.Empty
                && selected.PeriodId != Guid.Empty && account.Organizations.Contains(selected) =>
                Show(draft with { Organization = selected }, HelpdeskChatStep.Type, account),
            "Problem" => Show(draft with { Type = HelpdeskRequestType.Problem }, HelpdeskChatStep.Description, account),
            "Improvement" => Show(draft with { Type = HelpdeskRequestType.Improvement }, HelpdeskChatStep.Description, account),
            "Shared" => Show(draft with { Visibility = HelpdeskVisibility.Shared }, HelpdeskChatStep.Photos, account),
            "Private" => Show(draft with { Visibility = HelpdeskVisibility.Private }, HelpdeskChatStep.Photos, account),
            "Review" => Show(draft, HelpdeskChatStep.Review, account),
            "Change" => Show(draft, HelpdeskChatStep.Change, account),
            "EditOrg" => Show(draft with { Organization = null, Type = null, Description = null, Visibility = null, Photos = [] },
                HelpdeskChatStep.Organization, account),
            "EditType" => Show(draft, HelpdeskChatStep.Type, account),
            "EditText" => Show(draft, HelpdeskChatStep.Description, account),
            "EditPrivacy" => Show(draft, HelpdeskChatStep.Privacy, account),
            "EditPhotos" => Show(draft, HelpdeskChatStep.Photos, account),
            "Send" when draft.Step == HelpdeskChatStep.Review => Show(draft, HelpdeskChatStep.Confirmed, account),
            _ => null,
        };
    }
}
