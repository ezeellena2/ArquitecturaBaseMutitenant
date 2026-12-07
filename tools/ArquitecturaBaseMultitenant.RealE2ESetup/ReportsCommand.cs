using System.Text.Json;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.RealE2ESetup;

/// <summary>
/// La orden «reports» del E2E real de reportes (verificación de la etapa catalogo-y-reportes): «secondOrganization» crea otra
/// cuenta, Dueña de otra organización (la B), para pedir desde ahí por su id el reporte de la organización de la preparación E7.
/// Solo correos sintéticos de prueba.
/// </summary>
internal sealed partial class ReportsCommand(IServiceProvider services)
{
    private const int MaxName = 60;

    public async Task<object> ExecuteAsync(JsonElement command, CancellationToken ct) => Text(command, "kind") switch
    {
        "secondOrganization" => await SecondOrganizationAsync(command, ct),
        _ => throw new InvalidOperationException("Unsupported isolated reports command."),
    };

    private async Task<object> SecondOrganizationAsync(JsonElement command, CancellationToken ct)
    {
        var address = Text(command, "email");
        var name = Text(command, "name");
        if (!SyntheticEmail().IsMatch(address)) throw new InvalidOperationException("The second owner must use a synthetic test address.");
        if (name.Length is 0 or > MaxName || name.Any(char.IsControl)) throw new InvalidOperationException("The organization name is not valid.");
        var email = Email.Create(address);
        if (email.IsFailure) throw new InvalidOperationException("The second owner address is not valid.");
        var (businessId, _) = await E7Preparation.CreateOwnerAsync(services, email.Value, name, ct);
        return new { tenantId = businessId };
    }

    private static string Text(JsonElement command, string name) =>
        command.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()!
            : throw new InvalidOperationException("The reports command is missing a field.");

    [GeneratedRegex(@"^e2e-rep-[a-z0-9-]{1,40}@example\.test$")]
    private static partial Regex SyntheticEmail();
}
