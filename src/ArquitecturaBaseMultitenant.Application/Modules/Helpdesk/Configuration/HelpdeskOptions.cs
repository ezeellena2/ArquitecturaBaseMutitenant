using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;

/// <summary>Conexión del despliegue con el soporte del proveedor, separada de los topes de Plataforma.</summary>
public sealed class HelpdeskOptions
{
    public const string SectionName = "Helpdesk";
    public HelpdeskJiraOptions Jira { get; set; } = new();
    public string? CustomerLabel { get; set; }
    public bool SyncWorkerEnabled { get; set; } = true;

    /// <summary>Habilitar en el despliegue siguiente, cuando todos los despachadores reconozcan IsJoin (ADR 0060).</summary>
    public bool JoinWritesEnabled { get; set; }

    /// <summary>Lleva las fallas automáticas a Jira. Nace apagado: la app ya las registra y las muestra sin salir de ella.</summary>
    public bool IncidentWritesEnabled { get; set; }
}

/// <summary>La cuenta de servicio y la firma entrante usan secretos distintos y no se imprimen.</summary>
public sealed class HelpdeskJiraOptions
{
    public string? BaseUrl { get; set; }
    public string? ProjectKey { get; set; }
    public string? ProblemIssueTypeId { get; set; }
    public string? ImprovementIssueTypeId { get; set; }
    public string? AccountEmail { get; set; }
    public string? ApiToken { get; set; }
    public string? WebhookSecret { get; set; }
}

/// <summary>Impide ofrecer una conexión incompleta y solo identifica las claves que hay que corregir.</summary>
internal sealed partial class HelpdeskOptionsValidator : IValidateOptions<HelpdeskOptions>
{
    public ValidateOptionsResult Validate(string? name, HelpdeskOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var jira = options.Jira;
        var failures = new List<string>();
        if (!string.IsNullOrWhiteSpace(jira.BaseUrl) || !string.IsNullOrWhiteSpace(jira.AccountEmail)
            || !string.IsNullOrWhiteSpace(jira.ApiToken))
        {
            if (!Uri.TryCreate(jira.BaseUrl, UriKind.Absolute, out var site) || site.Scheme != Uri.UriSchemeHttps
                || site.UserInfo.Length != 0 || site.Query.Length != 0 || site.Fragment.Length != 0 || site.AbsolutePath != "/")
                failures.Add("Helpdesk:Jira:BaseUrl must be an HTTPS site URL without credentials, path, query or fragment.");
            if (Email.Create(jira.AccountEmail).IsFailure) failures.Add("Invalid Helpdesk:Jira:AccountEmail.");
            if (string.IsNullOrWhiteSpace(jira.ApiToken)) failures.Add("Missing Helpdesk:Jira:ApiToken.");
        }
        if (jira.ProjectKey != "SOP") failures.Add("Helpdesk:Jira:ProjectKey must identify the support project SOP.");
        if (string.IsNullOrWhiteSpace(jira.ProblemIssueTypeId)) failures.Add("Missing Helpdesk:Jira:ProblemIssueTypeId.");
        if (string.IsNullOrWhiteSpace(jira.ImprovementIssueTypeId)) failures.Add("Missing Helpdesk:Jira:ImprovementIssueTypeId.");
        if (options.CustomerLabel is null || !CustomerLabelFormat().IsMatch(options.CustomerLabel))
            failures.Add("Invalid Helpdesk:CustomerLabel. Use cliente- followed by the short installation name.");
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    [GeneratedRegex(@"\Acliente-[a-z][a-z0-9]{1,11}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CustomerLabelFormat();
}
