namespace ArquitecturaBaseMultitenant.Application.Models.Tenancy;

public sealed record MemberNoticeRow(Guid UserId, string Name, string? VerifiedEmail, string Culture, string TimeZoneId)
{
    public override string ToString() => nameof(MemberNoticeRow);
}
