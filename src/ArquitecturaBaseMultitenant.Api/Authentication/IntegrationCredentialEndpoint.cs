namespace ArquitecturaBaseMultitenant.Api.Authentication;

/// <summary>Marca el POST del transporte MCP, único punto que acepta sus credenciales.</summary>
internal sealed class IntegrationCredentialEndpoint
{
    internal const string SchemeName = "IntegrationCredential";

    internal static bool IsPost(HttpContext context) => HttpMethods.IsPost(context.Request.Method)
        && context.GetEndpoint()?.Metadata.GetMetadata<IntegrationCredentialEndpoint>() is not null;
}
