using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Models.Tenancy;

public sealed record MemberDocumentPreferencesRow(string? Name, string TimeZoneId)
{
    public override string ToString() => nameof(MemberDocumentPreferencesRow);
}

public sealed record MemberNoticeRow(Guid UserId, string Name, Email? VerifiedEmail, string Culture, string TimeZoneId)
{
    public override string ToString() => nameof(MemberNoticeRow);
}
