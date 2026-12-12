using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

internal static class FormLibraryContractExamples
{
    private const string TemplateName = "Visita a cliente";
    private const string Prefix = "VIS";
    private const string SubmitLabel = "Enviar";
    private const string Operator = "Operadora de Plataforma";
    private const string Reason = "Lista para usar";
    private const string TemplatePath = "/templates/{id}";
    private const string CategoryPath = "/template-categories/{id}";

    private static readonly Guid TemplateId = Guid.Parse("22000000-0000-4000-8000-000000000001");
    private static readonly Guid CategoryId = Guid.Parse("22000000-0000-4000-8000-000000000002");
    private static readonly Guid QuestionId = Guid.Parse("22000000-0000-4000-8000-000000000003");
    private static readonly Guid FormId = Guid.Parse("22000000-0000-4000-8000-000000000004");
    private static readonly DateTime PublishedAt = new(2026, 12, 10, 13, 0, 0, DateTimeKind.Utc);
    private static readonly FormTemplateCategoryLabel Category = new(CategoryId, "Comercial");
    private static readonly FormTemplateQuestion Email = new(QuestionId, FormQuestionType.Email, "Correo de contacto", true);
    private static readonly FormTemplateRule Approval = new(FormRuleEvent.Received, [],
        [new FormTemplateRuleAction(FormRuleActionKind.RequestApproval, RoleHint: "Supervisor")]);
    private static readonly FormTemplateDraft Draft = new(TemplateName, "Registro de visitas.", Prefix, SubmitLabel, FormAudience.Employees,
        [Email], [], [], [Approval]);
    private static readonly FormTemplateDetailResponse NewTemplate = new(TemplateId, FormTemplateState.Draft, Category,
        Draft with { Questions = [], Rules = [] }, false, null, null, 0, 1);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static IReadOnlyDictionary<string, JsonNode>? Request(string path, HttpMethod method)
    {
        object? value = path switch
        {
            "/templates" when method == HttpMethod.Post => new CreateFormTemplateHttpRequest(TemplateName, CategoryId),
            TemplatePath + "/draft" => new SaveFormTemplateDraftHttpRequest(Draft, CategoryId, 1),
            TemplatePath + "/publish" => new PublishFormTemplateHttpRequest(1, Reason),
            TemplatePath + "/retire" => new RetireFormTemplateHttpRequest(2, "Se actualizará el proceso."),
            "/template-categories" when method == HttpMethod.Post => new CreateFormTemplateCategoryHttpRequest(Category.Name, "Organizar la biblioteca."),
            CategoryPath when method == HttpMethod.Put => new UpdateFormTemplateCategoryHttpRequest("Ventas", 1, "Actualizar el nombre."),
            CategoryPath when method == HttpMethod.Delete => new DeleteFormTemplateCategoryHttpRequest(1, "La categoría quedó vacía."),
            CategoryPath + "/move" => new MoveFormTemplateCategoryHttpRequest(FormCatalogMoveDirection.Up, 1, "Ordenar la biblioteca."),
            TemplatePath + "/use" => new UseFormTemplateHttpRequest(TemplateName, Prefix),
            _ => null,
        };
        return value is null ? null : new Dictionary<string, JsonNode>
        {
            ["e22.request"] = JsonSerializer.SerializeToNode(value, Json)!,
        };
    }

    public static void Response(string path, HttpMethod method, bool platform, OpenApiOperation operation)
    {
        if (operation.Responses is not { } responses) return;
        if (path == TemplatePath + "/use" && responses.TryGetValue("201", out var createdResponse) && createdResponse is OpenApiResponse created)
        {
            created.Headers ??= new Dictionary<string, IOpenApiHeader>();
            created.Headers["Location"] = new OpenApiHeader
            {
                Description = "Ruta de la ficha del formulario nuevo.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uri-reference" },
            };
        }
        if (!responses.TryGetValue("200", out var success) && !responses.TryGetValue("201", out success)) return;
        if (success.Content?.TryGetValue("application/json", out var media) != true || media is null) return;
        success.Content.Remove("text/plain");
        success.Content.Remove("text/json");

        object body = path switch
        {
            "/templates" when method == HttpMethod.Post => NewTemplate,
            "/templates" when platform => Page(new FormTemplateListItemResponse(
                TemplateId, TemplateName, Category, FormTemplateState.Published, 0, PublishedAt)),
            "/templates" => Page(new FormLibraryItemResponse(
                TemplateId, TemplateName, Draft.Description, Category, Draft.Audience, 1, 0, null)),
            "/templates/filter-counts" => new FormTemplateFilterCountsResponse(1, 0, 1, 0),
            TemplatePath when platform => NewTemplate with
            {
                State = FormTemplateState.Published,
                Draft = Draft,
                Version = 2,
                PublishedVersion = new FormTemplatePublishedResponse(1, PublishedAt, Operator)
            },
            TemplatePath => new FormLibraryDetailResponse(TemplateId, 1, TemplateName, Draft.Description, Category,
                Draft.Audience, Prefix, SubmitLabel, [Email], [], [], [Approval], false, null),
            TemplatePath + "/versions" => new CursorResult<FormTemplateVersionResponse>([new(1, PublishedAt, Operator, Reason)], null, false),
            TemplatePath + "/publication-checks" => new FormTemplatePublicationCheckResponse(true, 1, PublishedAt, [], []),
            TemplatePath + "/publish" => new FormTemplatePublishResponse(1, 2),
            "/template-categories" when method == HttpMethod.Post => new PlatformFormTemplateCategoryResponse(CategoryId, Category.Name, 1, 0, 1),
            "/template-categories" when platform => Page(new PlatformFormTemplateCategoryResponse(CategoryId, Category.Name, 1, 1, 1)),
            "/template-categories" => Page(new FormLibraryCategoryResponse(CategoryId, Category.Name, 1)),
            TemplatePath + "/use-proposal" => new FormTemplateUseProposalResponse(TemplateName, Prefix),
            TemplatePath + "/use" => new FormDetailResponse(FormId, TemplateName, Prefix, false, Draft.Audience, SubmitLabel,
                [new(QuestionId, FormQuestionType.Email, Email.Label, null, true, null, null, null, null, null, null, [])],
                [], null, null, true, true, false, PublishedAt, Operator, 1, null, false, null),
            _ => new VersionResponse(2),
        };
        Add(media, "e22.contract", body);
        if (method == HttpMethod.Get && path is "/templates" or "/template-categories")
            Add(media, "e22.empty", new PagedResult<object>([], 1, PagedRequest.DefaultPageSize, 0));
        if (path == TemplatePath + "/versions")
            Add(media, "e22.empty", new CursorResult<FormTemplateVersionResponse>([], null, false));
        if (path == TemplatePath + "/publication-checks")
            Add(media, "e22.blocked", new FormTemplatePublicationCheckResponse(false, 1, PublishedAt,
                [new(QuestionId, null, null, "questions[0].label", FormTemplateErrors.Incomplete.Code, null, null)], []));
    }

    private static PagedResult<T> Page<T>(T item) => new([item], 1, PagedRequest.DefaultPageSize, 1);

    private static void Add(OpenApiMediaType media, string key, object value)
    {
        media.Examples ??= new Dictionary<string, IOpenApiExample>(StringComparer.Ordinal);
        media.Examples[key] = new OpenApiExample { Value = JsonSerializer.SerializeToNode(value, Json) };
    }
}
