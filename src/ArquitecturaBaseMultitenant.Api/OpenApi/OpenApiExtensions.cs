using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.OpenApi;

/// <summary>Ajusta el contrato OpenAPI a la serialización real de la API y publica la documentación solo en Development.</summary>
internal static class OpenApiExtensions
{
    private const string DocumentUrl = "/openapi/v1.json";
    private const string PlatformFeatureSourceSchemaId = "TenantFeatureSource";

    public static IServiceCollection AddOpenApiDocumentation(this IServiceCollection services)
    {
        services.AddSingleton<IHttpContractContributor, IdentityContractContributor>();
        services.AddSingleton<IHttpContractContributor, ValidationContractContributor>();
        // Después del validador: fija las formas cerradas del contrato E9 aunque un validador publique otras cotas.
        services.AddSingleton<IHttpContractContributor, SecurityContractContributor>();
        // Segunda parte de la base de la 12: delegación, topes de correo, entrega de invitaciones y plazos de Plataforma.
        services.AddSingleton<IHttpContractContributor, AdministrationContractContributor>();
        services.AddSingleton<SharedContractRules>();
        services.AddOpenApi(options =>
        {
            options.CreateSchemaReferenceId = SchemaReferenceId;
            options.AddSchemaTransformer((schema, context, _) =>
            {
                // Per-property input converters can otherwise leave string schemas empty.
                if (context.JsonTypeInfo.Type == typeof(string)
                    || context.JsonTypeInfo.Type == typeof(Email))
                {
                    schema.Type = IsNullable(context.JsonPropertyInfo)
                        ? JsonSchemaType.String | JsonSchemaType.Null
                        : JsonSchemaType.String;
                }

                var valueType = Nullable.GetUnderlyingType(context.JsonTypeInfo.Type)
                    ?? context.JsonTypeInfo.Type;
                if (valueType.IsEnum)
                {
                    schema.Type = IsNullable(context.JsonPropertyInfo)
                        || Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) is not null
                            ? JsonSchemaType.String | JsonSchemaType.Null
                            : JsonSchemaType.String;
                }
                if (valueType == typeof(DateTime) || valueType == typeof(DateTimeOffset))
                {
                    schema.Type = IsNullable(context.JsonPropertyInfo)
                        || Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) is not null
                            ? JsonSchemaType.String | JsonSchemaType.Null
                            : JsonSchemaType.String;
                    schema.Format = "date-time";
                }
                // Fechas y horas civiles: texto con el formato fijo de DateOnlyConverter y TimeOnlyConverter.
                if (valueType == typeof(DateOnly) || valueType == typeof(TimeOnly))
                {
                    schema.Type = IsNullable(context.JsonPropertyInfo)
                        || Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) is not null
                            ? JsonSchemaType.String | JsonSchemaType.Null
                            : JsonSchemaType.String;
                    schema.Format = valueType == typeof(DateOnly) ? "date" : "time";
                }

                if (context.JsonTypeInfo.Kind == JsonTypeInfoKind.Object && schema.Required is not null)
                {
                    foreach (var property in context.JsonTypeInfo.Properties.Where(IsNullable))
                    {
                        schema.Required.Remove(property.Name);
                    }
                }

                if (typeof(PagedRequest).IsAssignableFrom(context.JsonTypeInfo.Type) && schema.Properties is not null)
                {
                    schema.Properties["pageSize"] = CreatePageSizeSchema();
                }

                if (context.JsonTypeInfo.Type == typeof(ProblemDetails))
                {
                    DescribeProblemExtensions(schema);
                }

                return Task.CompletedTask;
            });

            options.AddOperationTransformer((operation, context, _) =>
            {
                if (operation.Parameters is not null)
                {
                    foreach (var parameter in operation.Parameters.OfType<OpenApiParameter>()
                        .Where(parameter => parameter.In == ParameterLocation.Query &&
                            string.Equals(parameter.Name, "pageSize", StringComparison.OrdinalIgnoreCase)))
                    {
                        parameter.Schema = CreatePageSizeSchema();
                    }
                }

                if (context.Description.ActionDescriptor is ControllerActionDescriptor controller
                    && controller.MethodInfo.GetCustomAttribute<BoundedLegacyCollectionAttribute>() is { } legacy)
                {
                    operation.Deprecated = true;
                    operation.Description = $"Legacy bounded array: at most {legacy.MaxItems} items. Use {legacy.Successor} for paging and search.";
                    operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                    operation.Extensions["x-successor"] = new JsonNodeExtension(JsonValue.Create(legacy.Successor)!);
                    if (operation.Responses?.TryGetValue("200", out var response) == true && response.Content is not null)
                        foreach (var media in response.Content.Values)
                            if (media.Schema is OpenApiSchema schema) schema.MaxItems = legacy.MaxItems;
                }

                return Task.CompletedTask;
            });

            options.AddDocumentTransformer((document, context, _) =>
            {
                document.Components ??= new OpenApiComponents();
                document.Components.Schemas ??= new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal);
                document.Components.Schemas["PagedRequest"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Object,
                    Properties = new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal)
                    {
                        ["page"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" },
                        ["pageSize"] = CreatePageSizeSchema(),
                        ["sort"] = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null },
                        ["search"] = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null },
                    },
                };

                foreach (var contributor in context.ApplicationServices.GetServices<IHttpContractContributor>())
                    contributor.Describe(document);
                // Al final, para que ningún contribuidor quite de sus rutas los errores transversales.
                context.ApplicationServices.GetRequiredService<SharedContractRules>().Apply(document);
                // Último: el contrato sale igual en Windows y en Linux (KAN-164).
                OpenApiLineEndings.Normalize(document);

                return Task.CompletedTask;
            });
        });
        services.Configure<MvcOptions>(options => options.Conventions.Add(new ProblemResponsesConvention()));
        return services;
    }

    private static string? SchemaReferenceId(JsonTypeInfo typeInfo)
    {
        var type = Nullable.GetUnderlyingType(typeInfo.Type) ?? typeInfo.Type;
        // El enum de Plataforma conserva el esquema de siempre aunque el dominio sume orígenes (ADR 0069).
        if (type == typeof(PlatformFeatureSource)) return PlatformFeatureSourceSchemaId;
        if (HttpContractSchemaNameAttribute.Read(type) is { } name) return name;
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(PagedResult<>)
            && HttpContractSchemaNameAttribute.Read(type.GenericTypeArguments[0]) is { } itemName)
            return "PagedResultOf" + itemName;
        return OpenApiOptions.CreateDefaultSchemaReferenceId(typeInfo);
    }

    private static OpenApiSchema CreatePageSizeSchema() => new()
    {
        Type = JsonSchemaType.Integer,
        Format = "int32",
        Enum = PagedRequest.AllowedPageSizes.Select(size => (JsonNode)JsonValue.Create(size)!).ToList(),
    };

    private static bool IsNullable(JsonPropertyInfo? property) =>
        property?.AttributeProvider is PropertyInfo source
        && new NullabilityInfoContext().Create(source).ReadState == NullabilityState.Nullable;

    private static void DescribeProblemExtensions(OpenApiSchema schema)
    {
        schema.Properties ??= new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal);
        schema.Properties["code"] = new OpenApiSchema { Type = JsonSchemaType.String };
        schema.Properties["traceId"] = new OpenApiSchema { Type = JsonSchemaType.String };
        schema.Properties["errors"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            AdditionalProperties = new OpenApiSchema
            {
                Type = JsonSchemaType.Array,
                Items = new OpenApiSchema { Type = JsonSchemaType.String },
            },
        };
        schema.Properties["retryAfter"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Integer | JsonSchemaType.Null,
            Format = "int32",
        };
        schema.Properties["attemptsLeft"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Integer | JsonSchemaType.Null,
            Format = "int32",
        };
        // De qué organización habla el error, por ejemplo si está suspendida o en mantenimiento.
        schema.Properties["organizationName"] = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null };
        schema.Properties["tenantId"] = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null, Format = "uuid" };
        schema.Required ??= new HashSet<string>(StringComparer.Ordinal);
        schema.Required.Add("code");
        schema.Required.Add("traceId");
    }

    public static WebApplication MapOpenApiDocumentation(this WebApplication app)
    {
        app.MapOpenApi();
        app.UseSwaggerUI(options => options.SwaggerEndpoint(DocumentUrl, "ArquitecturaBaseMultitenant v1"));
        return app;
    }
}
