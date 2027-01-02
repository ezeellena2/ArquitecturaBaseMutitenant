using System.Globalization;
using System.Resources;

namespace ArquitecturaBaseMultitenant.Application.Resources;

/// <summary>Expone mensajes de validación desde los recursos de la cultura activa para mantenerlos fuera de las reglas.</summary>
public static class ValidationTexts
{
    internal static ResourceManager ResourceManager { get; } =
        new("ArquitecturaBaseMultitenant.Application.Resources.Validation", typeof(ValidationTexts).Assembly);

    public static string Required => Get(nameof(Required));

    public static string MaxLength => Get(nameof(MaxLength));

    public static string EmailInvalid => Get(nameof(EmailInvalid));

    public static string DomainInvalid => Get(nameof(DomainInvalid));

    public static string PageInvalid => Get(nameof(PageInvalid));

    public static string PageSizeInvalid => Get(nameof(PageSizeInvalid));

    public static string CursorInvalid => Get(nameof(CursorInvalid));

    public static string CursorLimitInvalid => Get(nameof(CursorLimitInvalid));

    public static string SortNotAllowed => Get(nameof(SortNotAllowed));

    public static string ReturnUrlInvalid => Get(nameof(ReturnUrlInvalid));

    public static string LoginCodeFormat => Get(nameof(LoginCodeFormat));

    public static string TwoFactorCodeFormat => Get(nameof(TwoFactorCodeFormat));

    public static string RecoveryCodeFormat => Get(nameof(RecoveryCodeFormat));

    public static string RecoveryCodesSaved => Get(nameof(RecoveryCodesSaved));

    public static string EmailOrPhone => Get(nameof(EmailOrPhone));

    public static string CountryInvalid => Get(nameof(CountryInvalid));

    public static string CurrencyInvalid => Get(nameof(CurrencyInvalid));

    public static string TaxIdTypeInvalid => Get(nameof(TaxIdTypeInvalid));

    public static string RegistrationModeInvalid => Get(nameof(RegistrationModeInvalid));
    public static string FilterInvalid => Get(nameof(FilterInvalid));
    public static string NonceFormat => Get(nameof(NonceFormat));
    public static string RecoveryMethodRepeated => Get(nameof(RecoveryMethodRepeated));
    public static string RecoveryPhoneRepeated => Get(nameof(RecoveryPhoneRepeated));
    public static string OwnedOrganizationsRange => Get(nameof(OwnedOrganizationsRange));

    public static string RateLimitPermitRange => Get(nameof(RateLimitPermitRange));

    public static string RateLimitWindowRange => Get(nameof(RateLimitWindowRange));

    /// <summary>Un número entero dentro de sus cotas, que recibe como {From} y {To}.</summary>
    public static string NumberRange => Get(nameof(NumberRange));

    public static string SecureUrlInvalid => Get(nameof(SecureUrlInvalid));

    public static string PermissionUnknown => Get(nameof(PermissionUnknown));

    public static string CultureInvalid => Get(nameof(CultureInvalid));

    public static string TimeZoneInvalid => Get(nameof(TimeZoneInvalid));

    public static string CreatedWithinDaysInvalid => Get(nameof(CreatedWithinDaysInvalid));

    public static string InvitationChannelInvalid => Get(nameof(InvitationChannelInvalid));

    public static string InvitationEmailRequired => Get(nameof(InvitationEmailRequired));

    public static string SlugInvalid => Get(nameof(SlugInvalid));

    public static string WebsiteInvalid => Get(nameof(WebsiteInvalid));

    public static string LogoInvalid => Get(nameof(LogoInvalid));

    public static string LogoRemoveConflict => Get(nameof(LogoRemoveConflict));

    public static string ReportDimensionUnknown => Get(nameof(ReportDimensionUnknown));

    public static string ReportOperatorNotAllowed => Get(nameof(ReportOperatorNotAllowed));

    public static string ReportValueInvalid => Get(nameof(ReportValueInvalid));

    public static string ReportMixedCurrencies => Get(nameof(ReportMixedCurrencies));

    public static string JobDaysInvalid => Get(nameof(JobDaysInvalid));

    public static string JobTimeInvalid => Get(nameof(JobTimeInvalid));

    public static string JobPauseInvalid => Get(nameof(JobPauseInvalid));

    public static string ReportTooComplex => Get(nameof(ReportTooComplex));

    public static string ModuleExpiryShortens(string currentEnd) =>
        Get(nameof(ModuleExpiryShortens)).Replace("{0}", currentEnd, StringComparison.Ordinal);

    private static string Get(string key) => ResourceManager.GetString(key, CultureInfo.CurrentUICulture) ?? key;
}
