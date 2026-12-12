using System.Globalization;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal static partial class WhatsAppReplyPolicy
{
    internal static Result<string> Check(string? reply, int maxLength)
    {
        var clean = TextNormalizer.Clean(reply);
        if (clean is null) return WhatsAppAssistantErrors.ReplyNotAllowed;
        if (clean.Length > maxLength) return WhatsAppAssistantErrors.ReplyTooLong;
        if (ContactLink().IsMatch(clean) || PhoneCandidate().Matches(clean).Any(match => IsPhone(match.Value)))
            return WhatsAppAssistantErrors.ReplyNotAllowed;
        return clean;
    }

    private static bool IsPhone(string value) => value.Count(char.IsDigit) >= 7 &&
        !DateOnly.TryParseExact(value, ["yyyy-MM-dd", "dd.MM.yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    [GeneratedRegex(@"\b[a-z][a-z0-9+.-]*://|\bwww\.|\b[a-z0-9._%+-]+@[a-z0-9.-]+\.[a-z]{2,}|\b(?:[a-z0-9-]+\.)+(?:com|org|net|ar|io|co|me|app|gov|edu)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ContactLink();

    [GeneratedRegex(@"(?<!\p{L})\+?\d(?:[\d(). -]*\d)(?!\p{L})", RegexOptions.CultureInvariant)]
    private static partial Regex PhoneCandidate();
}
