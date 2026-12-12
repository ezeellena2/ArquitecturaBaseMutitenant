using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

internal sealed partial class FormsContractContributor
{
    private static List<HttpContractError> FormOperationErrors() =>
    [
        HttpContractDocumentation.CoreError(401, "Http.Unauthorized"),
        HttpContractDocumentation.CoreError(403, "Http.Forbidden"),
        HttpContractDocumentation.CoreError(403, "Legal.AcceptanceRequired"),
        HttpContractDocumentation.CoreError(404, "Http.NotFound"),
        HttpContractDocumentation.CoreError(500, "General.Unexpected"),
    ];

    private static void AddIdempotencyErrors(List<HttpContractError> errors) =>
        errors.AddRange([
            HttpContractDocumentation.CoreError(400, "Request.IdempotencyKeyRequired"),
            HttpContractDocumentation.CoreError(422, "Request.IdempotencyKeyReused"),
            HttpContractDocumentation.CoreError(409, "Request.InProgress"),
        ]);

    private static void DescribeStandardPageQuery(OpenApiOperation operation)
    {
        DescribeEntryQuery(operation, "page", LogicInteger("1", "1000000"));
        DescribeEntryQuery(operation, "pageSize", new OpenApiSchema
        {
            Type = JsonSchemaType.Integer,
            Default = JsonValue.Create(PagedRequest.DefaultPageSize),
            Enum = [.. PagedRequest.AllowedPageSizes.Select(size => (JsonNode)JsonValue.Create(size)!)],
        });
        DescribeEntryQuery(operation, "search", new OpenApiSchema { Type = JsonSchemaType.String, MaxLength = PagedRequest.MaxSearchLength });
    }
}
