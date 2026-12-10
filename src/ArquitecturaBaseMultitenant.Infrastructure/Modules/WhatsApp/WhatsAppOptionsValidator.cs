using System.Text.RegularExpressions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ArquitecturaBaseMultitenant.Application.Configuration.Auth;
namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

internal sealed partial class WhatsAppOptionsValidator(IOptions<LoginCodeOptions> loginCodes,
    IHostEnvironment? environment = null) : IValidateOptions<WhatsAppOptions>
{
    internal const int MinVerifyTokenLength = 32;

    public ValidateOptionsResult Validate(string? name, WhatsAppOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        if (loginCodes.Value.LifetimeMinutes != 10) failures.Add("WhatsApp Authentication template requires Authentication:LoginCode:LifetimeMinutes=10.");
        if (!string.IsNullOrWhiteSpace(options.PhoneNumberId) && string.IsNullOrWhiteSpace(options.AccessToken)) failures.Add("Missing WhatsApp:AccessToken.");
        var app = !string.IsNullOrWhiteSpace(options.AppSecret);
        var verify = !string.IsNullOrWhiteSpace(options.VerifyToken);
        if (app && !verify) failures.Add("Missing WhatsApp:VerifyToken; WhatsApp:AppSecret requires both webhook secrets.");
        if (verify && !app) failures.Add("Missing WhatsApp:AppSecret; WhatsApp:VerifyToken requires both webhook secrets.");
        var appId = !string.IsNullOrWhiteSpace(options.AppId);
        var signupConfig = !string.IsNullOrWhiteSpace(options.EmbeddedSignupConfigId);
        if (appId && !signupConfig) failures.Add("Missing WhatsApp:EmbeddedSignupConfigId; WhatsApp:AppId requires both embedded signup settings.");
        if (signupConfig && !appId) failures.Add("Missing WhatsApp:AppId; WhatsApp:EmbeddedSignupConfigId requires both embedded signup settings.");
        if ((appId || signupConfig) && !app && !verify)
        {
            failures.Add("Missing WhatsApp:AppSecret; WhatsApp embedded signup requires both webhook secrets.");
            failures.Add("Missing WhatsApp:VerifyToken; WhatsApp embedded signup requires both webhook secrets.");
        }
        if (verify && environment is not null && !environment.IsDevelopment() && !environment.IsEnvironment("Testing")
            && options.VerifyToken!.Trim().Length < MinVerifyTokenLength)
            failures.Add($"WhatsApp:VerifyToken must be at least {MinVerifyTokenLength} characters outside Development and Testing.");
        if (options.GraphApiVersion is null || !GraphVersion().IsMatch(options.GraphApiVersion)) failures.Add("WhatsApp:GraphApiVersion must look like v25.0.");
        if (options.MediaHosts is not { Length: > 0 } || options.MediaHosts.Any(host => !WhatsAppMediaHostPolicy.IsValidPattern(host)))
            failures.Add("WhatsApp:MediaHosts requires DNS names or subdomain patterns like *.example.com.");
        if (options.AllowedCountries is null || options.AllowedCountries.Length == 0
            || options.AllowedCountries.Any(value => value is null || value.Length != 2 || value.Any(c => c is < 'A' or > 'Z')))
            failures.Add("WhatsApp:AllowedCountries requires ISO alpha-2 country codes.");
        if (options.Templates is null) failures.Add("Missing WhatsApp:Templates.");
        else foreach (var template in WhatsAppTemplateCatalog.Build(options.Templates))
            if (string.IsNullOrWhiteSpace(template.Name) || template.Name.Any(value => !char.IsAsciiLetterLower(value) && !char.IsAsciiDigit(value) && value != '_'))
                failures.Add("Invalid WhatsApp:Templates:" + template.Key + ".");
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
    [GeneratedRegex(@"^v\d+\.\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex GraphVersion();
}
