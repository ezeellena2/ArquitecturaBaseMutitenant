using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.OpenApi;
using FormsPermissions = ArquitecturaBaseMultitenant.Domain.Authorization.Permissions.Forms;
using UsersPermissions = ArquitecturaBaseMultitenant.Domain.Authorization.Permissions.Users;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

/// <summary>
/// Los datos de las personas (E16): definirlos, la tabla de valores, la pestaña «Datos» de la ficha de una persona y las listas
/// para elegir. Contrato publicado en la K1: cada ruta responde 501 hasta que su tarea la conecte con su servicio.
/// </summary>
internal sealed partial class FormsContractContributor
{
    private const string PersonDataPrefix = FormsPrefix + "/person-data";

    private static bool IsPersonDataPath(string path) =>
        path == PersonDataPrefix || path.StartsWith(PersonDataPrefix + "/", StringComparison.Ordinal);

    /// <summary>«Como si lo recibiera» y el máximo por persona de una pregunta con filtros (E16): solo leen, con <c>formcatalogs.read</c>.</summary>
    private static bool IsOfferPath(string path) =>
        path.EndsWith("/offer-previews", StringComparison.Ordinal) || path.EndsWith("/offer-maximums", StringComparison.Ordinal);

    /// <summary>Los datos de <c>ValueRemovalNotConfirmed</c> (cuántas personas tienen el dato) y de <c>RecipientDataMissing</c> (el dato que falta).</summary>
    private static void DescribePersonDataProblemProperties(IDictionary<string, IOpenApiSchema> properties)
    {
        properties["count"] = new OpenApiSchema { Type = JsonSchemaType.Integer | JsonSchemaType.Null, Format = "int32" };
        properties[FormOfferErrors.DataNameKey] = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null };
    }

    /// <summary>
    /// Los valores de una persona van por la identidad de cada dato activo (hasta 20): al guardar, el texto o la identidad de la
    /// opción, o <c>null</c> para limpiarlo; al leer, <c>{value, label, inactive}</c> (precisión 1).
    /// </summary>
    private static void DescribePersonDataSchemas(IDictionary<string, IOpenApiSchema> schemas)
    {
        if (Property(schemas, "CreateFormPersonDataHttpRequest", "key") is { } key) key.Pattern = FieldKeyPattern;
        if (Property(schemas, "UpdateMemberPersonDataHttpRequest", "values") is { } delta)
        {
            delta.MaxProperties = FormPersonDataLimits.MaxActive;
            delta.AdditionalProperties = new OpenApiSchema
            {
                Type = JsonSchemaType.String | JsonSchemaType.Null,
                MaxLength = FormsTextLimits.PersonDataText,
            };
        }
        foreach (var holder in new[] { "FormPersonDataValuesRow", "FormMemberPersonDataResponse" })
            if (Property(schemas, holder, "values") is { } values) values.MaxProperties = FormPersonDataLimits.MaxActive;
    }

    private static void DescribePersonDataOperations(OpenApiDocument document)
    {
        foreach (var (path, item) in document.Paths.Where(pair => IsPersonDataPath(pair.Key)))
            foreach (var (method, operation) in item.Operations ?? [])
            {
                var idempotent = path == PersonDataPrefix && method == HttpMethod.Post;
                HttpContractDocumentation.Describe(document, path, method,
                    "Datos de las personas de la organización (E16). La organización sale del token; un dato o una persona ajenos, o con forms apagada, responden 404. "
                    + "Responde 501 General.Contract.NotImplemented hasta que su tarea conecte la ruta con su servicio. "
                    + PersonDataDescription(path, method),
                    PersonDataErrors(path, method), idempotent: idempotent, authenticated: true);
                operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                operation.Extensions["x-access"] = new JsonNodeExtension(JsonValue.Create("business")!);
                operation.Extensions["x-permissions"] = new JsonNodeExtension(
                    new JsonArray([.. PersonDataPermissions(path, method).Select(permission => (JsonNode)JsonValue.Create(permission)!)]));
                operation.Extensions["x-module-gate"] = new JsonNodeExtension(JsonValue.Create("feature:forms")!);
                if (idempotent) operation.Extensions["x-idempotency-mode"] = new JsonNodeExtension(JsonValue.Create("BufferedJson")!);
                foreach (var response in operation.Responses?.Values.AsEnumerable() ?? [])
                    if (response.Content?.ContainsKey("application/json") == true)
                    { response.Content.Remove("text/plain"); response.Content.Remove("text/json"); }
            }
    }

    /// <summary>La tabla de valores pide los dos permisos; las opciones de un dato y la ficha, <c>users.manage</c>; la lista de datos para un filtro, <c>forms.manage</c>.</summary>
    private static string[] PersonDataPermissions(string path, HttpMethod method) =>
        path.EndsWith("/values", StringComparison.Ordinal) ? [FormsPermissions.PersonDataManage, UsersPermissions.Read]
        : path == PersonDataPrefix + "/options" ? [FormsPermissions.Manage]
        : path.EndsWith("/{id}/options", StringComparison.Ordinal) || path.Contains("/members/", StringComparison.Ordinal) ? [UsersPermissions.Manage]
        : [FormsPermissions.PersonDataManage];

    private static List<HttpContractError> PersonDataErrors(string path, HttpMethod method)
    {
        var errors = new List<HttpContractError>
        {
            HttpContractDocumentation.CoreError(401, "Http.Unauthorized"),
            HttpContractDocumentation.CoreError(403, "Http.Forbidden"),
            HttpContractDocumentation.CoreError(403, "Legal.AcceptanceRequired"),
            HttpContractDocumentation.CoreError(404, "Http.NotFound"),
            HttpContractDocumentation.CoreError(500, "General.Unexpected"),
            HttpContractDocumentation.CoreError(501, ContractErrors.NotImplementedCode),
        };
        void Add(int status, string code, string? field = null) => errors.Add(FormTextError(status, code, field));

        var create = path == PersonDataPrefix && method == HttpMethod.Post;
        var update = path == PersonDataPrefix + "/{id}" && method == HttpMethod.Put;
        var member = path.EndsWith("/members/{memberId}", StringComparison.Ordinal);
        var updateMember = member && method == HttpMethod.Put;
        if (!member || updateMember) errors.Add(HttpContractDocumentation.CoreError(400, "Validation.Failed"));
        if (create)
            errors.AddRange([HttpContractDocumentation.CoreError(400, "Request.IdempotencyKeyRequired"),
                HttpContractDocumentation.CoreError(422, "Request.IdempotencyKeyReused"), HttpContractDocumentation.CoreError(409, "Request.InProgress")]);
        if (update || updateMember) errors.Add(HttpContractDocumentation.CoreError(409, "General.ConcurrencyConflict", "version"));
        if (path.Contains("/{id}", StringComparison.Ordinal)) Add(404, FormPersonDataErrors.NotFoundCode);
        if (member) Add(404, FormPersonDataErrors.MemberNotFoundCode);
        if (create || update)
        {
            Add(409, FormPersonDataErrors.TooManyCode);
            Add(400, FormPersonDataErrors.NameDuplicateCode, "name");
            Add(400, FormPersonDataErrors.SourceInvalidCode, "catalogId");
        }
        if (create)
        {
            Add(400, FormPersonDataErrors.KeyInvalidCode, "key");
            Add(400, FormPersonDataErrors.KeyDuplicateCode, "key");
        }
        if (update)
        {
            Add(409, FormPersonDataErrors.InUseCode);
            Add(400, FormPersonDataErrors.ValueRemovalNotConfirmedCode, "type");
        }
        if (updateMember) Add(400, FormPersonDataErrors.ValueInvalidCode, "values.{id}");
        return errors;
    }

    private static string PersonDataDescription(string path, HttpMethod method)
    {
        if (path == PersonDataPrefix) return method == HttpMethod.Get
            ? "Listado paginado (10 por defecto; 20, 50 o 100) con search (nombre o clave), status (All, Active o Inactive) y sort por name, key, type, catalogName o status, con - delante el otro sentido; sin sort, en su posición (264). usedBy trae hasta 5 nombres de formularios (null sin forms.read) y usedByCount, cuántos son; valueCount, cuántas personas tienen el dato."
            : "Alta con Location y la fila del dato: {name, key, type, catalogId?}. La clave cumple ^[a-z][a-z0-9_]{0,39}$, nace del nombre en la pantalla, queda fija y no se repite en la organización, tampoco con uno dado de baja. Hasta 20 datos activos (TooMany).";
        if (path == PersonDataPrefix + "/{id}") return "Guarda el dato con su versión: {name, type, catalogId?, isActive, version, confirmValueRemoval?}; la clave no viaja. En uso por el borrador o la versión activa de un formulario, el tipo, el catálogo y la baja dan InUse (forms con hasta 3 preguntas, null sin forms.read). Cambiar el tipo o el catálogo de un dato con valores pide confirmValueRemoval (ValueRemovalNotConfirmed con count). Reactivar respeta el tope de 20. Devuelve {version}.";
        if (path.EndsWith("/catalogs", StringComparison.Ordinal)) return "Los catálogos a mano activos que pueden ser la fuente de un dato, paginados, con search y optionsCount (precisión 2).";
        if (path.EndsWith("/values", StringComparison.Ordinal)) return "La tabla de las personas, paginada, sin correos ni miembros quitados: search por el nombre, status (el de la persona, como en Usuarios) y sort por name o attribute (con - delante el otro sentido); con attribute, sortAttributeId es el dato que ordena (un texto por su valor y uno de catálogo por el texto de su opción, con lo vacío al final en los dos sentidos, 264). Un sortAttributeId que no es un dato activo, o attribute sin él, da 400 en sortAttributeId. values va por la identidad de cada dato, con {value, label, inactive}; version es null si la persona todavía no tiene valores. Pide formpersondata.manage y users.read.";
        if (path == PersonDataPrefix + "/options") return "Los datos activos de tipo catálogo, paginados y con search, para el «Dato de la persona» de un filtro según quien lo recibe.";
        if (path.EndsWith("/{id}/options", StringComparison.Ordinal)) return "Las opciones activas de la fuente de un dato, paginadas y con search, para cargarlo en la ficha de una persona. No concede formcatalogs.read.";
        return method == HttpMethod.Get
            ? "La pestaña «Datos» de una persona: los datos activos de la organización (definitions), sus valores por la identidad del dato ({value, label, inactive}) y la versión de su fila, null si todavía no tiene."
            : "Guarda los valores de una persona por delta, con su versión (null si todavía no tiene fila): ausente conserva y null limpia; un texto hasta 300 y uno de catálogo con la identidad de una opción activa de su fuente (ValueInvalid en values.{id}). Sin cambios no escribe. Devuelve {version}.";
    }
}
