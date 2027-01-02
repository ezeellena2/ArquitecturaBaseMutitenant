using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;

/// <summary>Conexión del despliegue con el soporte del proveedor, separada de los topes de Plataforma.</summary>
public sealed class HelpdeskOptions
{
    public const string SectionName = "Helpdesk";
    public HelpdeskJiraOptions Jira { get; set; } = new();
    public HelpdeskClassificationRouteOptions Classification { get; set; } = new();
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

/// <summary>
/// Modelo y precios máximos admitidos para clasificar. No la encienden: hacen falta la conexión de OpenRouter y los dos
/// topes que carga Plataforma en pantalla. Si el proveedor cobra más que estos precios, no atiende el pedido.
/// </summary>
public sealed class HelpdeskClassificationRouteOptions
{
    public string Model { get; set; } = "anthropic/claude-haiku-5.5";
    public string Provider { get; set; } = "anthropic";
    public int MaxPromptTokens { get; set; } = 24_000;
    public int MaxCompletionTokens { get; set; } = 300;
    public decimal PromptPricePerMillion { get; set; } = 0.11m;
    public decimal CompletionPricePerMillion { get; set; } = 0.55m;

    internal OpenRouterClassificationTariff ToTariff() => new(new(Model, Provider, MaxCompletionTokens), MaxPromptTokens,
        PromptPricePerMillion, CompletionPricePerMillion);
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
        ValidateClassification(options.Classification, failures);
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void ValidateClassification(HelpdeskClassificationRouteOptions value, List<string> failures)
    {
        if (!RouteFormat().IsMatch(value.Model) || !value.Model.Contains('/', StringComparison.Ordinal))
            failures.Add("Invalid Helpdesk:Classification:Model. Use author/model.");
        if (!RouteFormat().IsMatch(value.Provider)) failures.Add("Invalid Helpdesk:Classification:Provider.");
        if (value.MaxPromptTokens is < 1_000 or > 100_000) failures.Add("Helpdesk:Classification:MaxPromptTokens must be between 1000 and 100000.");
        if (value.MaxCompletionTokens is < 50 or > 4_000) failures.Add("Helpdesk:Classification:MaxCompletionTokens must be between 50 and 4000.");
        if (!ValidPrice(value.PromptPricePerMillion)) failures.Add("Invalid Helpdesk:Classification:PromptPricePerMillion.");
        if (!ValidPrice(value.CompletionPricePerMillion)) failures.Add("Invalid Helpdesk:Classification:CompletionPricePerMillion.");
    }

    // Hasta seis decimales: el máximo por pedido entra exacto en la precisión técnica de los costos (ADR 0051).
    private static bool ValidPrice(decimal price) => price is > 0 and <= 1_000 && decimal.Round(price, 6, MidpointRounding.AwayFromZero) == price;

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9._:/-]{1,199}\z", RegexOptions.CultureInvariant)]
    private static partial Regex RouteFormat();

    [GeneratedRegex(@"\Acliente-[a-z][a-z0-9]{1,11}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CustomerLabelFormat();
}
