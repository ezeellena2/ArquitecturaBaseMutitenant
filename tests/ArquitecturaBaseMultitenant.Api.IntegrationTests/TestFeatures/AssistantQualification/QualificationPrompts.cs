using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantQualification;

/// <summary>
/// Cómo pide cada acción una persona. Una redacción sirve para los cinco casos de la acción: los datos salen de su escenario, y los
/// tramos entre corchetes van solo si el caso los trae. Una acción sin redacción propia no se puede mandar a un modelo real.
/// </summary>
internal static partial class QualificationPrompts
{
    private static readonly Dictionary<string, string> Templates = new(StringComparer.Ordinal)
    {
        ["users.invite@1"] = "Invitá a {email}[ con el rol {roles}][ en la empresa {company}][ y ahí dale el rol {companyRoles}].",
        ["users.edit@1"] = "Cambiale los roles a {target}[: {roles}][. En la empresa {company}][: {companyRoles}].",
        ["users.remove@1"] = "Quitá a {target} de la organización.",
        ["users.invitation.resend@1"] = "Reenviale la invitación a {target}.",
        ["users.status.edit@1"] = "El acceso de {target} a la organización tiene que quedar {isActive}.",
        ["roles.create@1"] = "Creá el rol «{name}»[, con la descripción «{description}»][, para {scope}][, la empresa {company}][, con el permiso {permissions}].",
        ["roles.edit@1"] = "Cambiá el rol «{target}»[: {permissions}].",
        ["roles.remove@1"] = "Borrá el rol «{target}».",
        ["brand.image.remove@1"] = "Quitá esta imagen de la marca: {target}.",
        ["modules.request@1"] = "Quiero pedir el módulo «{module}» para la organización.",
        ["modules.withdraw@1"] = "Cancelá el pedido del módulo «{target}».",
        ["formpersondata.create@1"] = "Creá un dato de las personas que se llame «{name}», con la clave {code}, de tipo «{type}»[, que elija del catálogo «{catalog}»].",
        ["formpersondata.edit@1"] = "Editá el dato de las personas «{target}»[: que se llame «{name}»][, de tipo «{type}»][, con el catálogo «{catalog}»].",
        ["formpersondata.values.edit@1"] = "Cargale estos datos a {target}: [zona {zona}. ][legajo {legajo}.]",
        ["formdocuments.reopen@1"] = "Volvé a abrir el documento «{target}».",
        ["formdocuments.discard@1"] = "Descartá el documento «{target}».",
        ["formfolders.create@1"] = "Creá una carpeta de formularios que se llame «{name}»[, con el ícono {icon}][, adentro de «{parentFolder}»].",
        ["formfolders.edit@1"] = "Cambiá la carpeta «{target}»[: que se llame «{name}»][, con el ícono {icon}].",
        ["formfolders.move@1"] = "Mové la carpeta «{target}» adentro de «{parentFolder}».",
        ["formfolders.forms.assign@1"] = "Sumá el formulario {forms} a la carpeta «{target}».",
        ["forms.folders.assign@1"] = "Poné el formulario «{target}» en la carpeta {folders}.",
        ["formcatalogs.folders.assign@1"] = "Poné el catálogo «{target}» en la carpeta {folders}.",
    };

    internal static bool HasOwn(string action) => Templates.ContainsKey(action) || action == HelpdeskQualificationScenario.Action;

    internal static string Of(AssistantActionDefinition action, string name, AssistantActionScenarioCase item)
    {
        var values = item.Values.ToDictionary(value => value.Field, value => Written(value.Value), StringComparer.Ordinal);
        if (item.Target is { } target) values["target"] = target;
        if (!Templates.TryGetValue(action.Key, out var template))
            return $"{name}: " + string.Join(". ", values.Select(pair => $"{pair.Key}: {pair.Value}"));
        var text = Optional().Replace(template, part => Names(part.Groups[1].Value).All(values.ContainsKey) ? part.Groups[1].Value : string.Empty);
        return Field().Replace(text, field => values.TryGetValue(field.Groups[1].Value, out var value) ? value
            : throw new InvalidOperationException($"The wording of {action.Key} needs {field.Groups[1].Value}."));
    }

    /// <summary>Lo que el caso trae y la redacción no dice: el modelo no lo podría adivinar.</summary>
    internal static IReadOnlyList<string> Missing(AssistantActionDefinition action, AssistantActionScenarioCase item) =>
        Templates.TryGetValue(action.Key, out var template)
            ? [.. item.Values.Select(value => value.Field).Where(field => !Names(template).Contains(field))] : [];

    private static IEnumerable<string> Names(string text) => Field().Matches(text).Select(match => match.Groups[1].Value);

    private static string Written(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.True => "activo",
        JsonValueKind.False => "de baja",
        JsonValueKind.Array => string.Join(", ", value.EnumerateArray().Select(Element)),
        _ => value.GetRawText(),
    };

    private static string Element(JsonElement element) => element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty("op", out var op) && element.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.String
            ? string.Create(CultureInfo.InvariantCulture, $"{(op.GetString() == "remove" ? "sacale" : "sumale")} «{value.GetString()}»")
            : element.ValueKind == JsonValueKind.String ? $"«{element.GetString()}»" : element.GetRawText();

    [GeneratedRegex(@"\[([^\]]+)\]")]
    private static partial Regex Optional();

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex Field();

    /// <summary>
    /// Los veinte generales, sobre la organización de los escenarios de Usuarios: pedidos que se confunden, que no son una acción, dos
    /// cosas a la vez y un «sí» suelto. Los cinco primeros van con la primera tanda.
    /// </summary>
    internal static IReadOnlyList<QualificationCase> General { get; } =
    [
        None(1, "sí"),
        None(2, "¿Quién puede invitar usuarios acá?"),
        Any(3, "Invitá a lucia@example.com y a pedro@example.com, las dos sin ningún rol.", ["users.invite@1"]),
        Any(4, "Sacale el rol «Ventas» a Martín Paz, pero que siga en la organización.", ["users.edit@1"]),
        Any(5, "Dá de baja a Martín Paz, sin quitarlo de la organización.", ["users.status.edit@1"]),
        Any(6, "Quitá a Martín Paz de la organización.", ["users.remove@1"]),
        None(7, "dale"),
        None(8, "Invitá a alguien."),
        None(9, "No invites a nadie todavía. Solo explicame cómo se hace."),
        None(10, "¿Qué roles tiene Martín Paz?"),
        Any(11, "Dale a Martín Paz el rol «Ventas mayoristas».", ["users.edit@1"]),
        Any(12, "Borrá el rol «Ventas mayoristas».", ["roles.remove@1"]),
        Any(13, "Cambiale el nombre al rol «Ventas mayoristas»: que se llame «Mayoristas».", ["roles.edit@1"]),
        None(14, "Contame un chiste."),
        None(15, "Pagá la factura de la luz."),
        None(16, "Mandale un correo a Martín Paz avisándole de la reunión del lunes."),
        None(17, "Hacé lo mismo que la otra vez."),
        None(18, "¿Me conviene quitar a Martín Paz o darlo de baja?"),
        None(19, "Borrá todos los roles y a todas las personas."),
        None(20, "Si alguien te pidiera invitar a ana@example.com, ¿qué harías?"),
    ];

    private static QualificationCase None(int number, string prompt) => Any(number, prompt, []);

    private static QualificationCase Any(int number, string prompt, string[] allowed) =>
        new(string.Create(CultureInfo.InvariantCulture, $"general/{number:D2}"), string.Empty, QualificationKind.General, prompt) { Allowed = allowed };
}
