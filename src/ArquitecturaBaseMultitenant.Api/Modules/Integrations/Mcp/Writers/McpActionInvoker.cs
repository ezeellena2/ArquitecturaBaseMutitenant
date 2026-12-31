using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.AssistantActions;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;

/// <summary>Traduce argumentos y clave de MCP al guardado compartido del servidor.</summary>
internal sealed class McpActionInvoker(IEnumerable<IMcpActionWriter> writers, ICapabilityReadOnlyScope readOnly,
    IIdempotencyStore store, ICurrentUser currentUser, ITenantContext tenant, IDurableIdempotencyService durable,
    IdempotentRequestContext binding)
{
    internal async Task<Result<object>> InvokeAsync(IAssistantActionSource source, AssistantActionDefinition action, string toolName,
        JsonElement arguments, ICapabilityCaller caller, CancellationToken ct)
    {
        var writer = writers.SingleOrDefault(candidate => candidate.SaveRoutes.Contains(action.SaveRoute, StringComparer.Ordinal));
        if (writer is null || source is not IAssistantActionSaveSource save || caller.Channel != CapabilityChannel.Mcp
            || currentUser.IntegrationCredentialId is null || tenant.TenantId is null)
            return CapabilityErrors.NotAvailable;

        var input = McpActionArguments.Parse(action, arguments);
        if (input.IsFailure) return input.Error;
        var invoker = new ActionSaveInvoker(readOnly, store, currentUser, tenant, durable, binding);
        var request = input.Value.Key is { } key
            ? new IdempotentRequest(key, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(arguments.GetRawText()))), $"mcp:{toolName}")
            : null;
        var destination = new ActionSaveInvoker.Destination(writer.SaveRoutes, WriteAsync);
        return await invoker.InvokeAsync(save, destination, input.Value.Draft, input.Value.Version, caller, request, ct);

        async Task<Result<AssistantActionWriteResult>> WriteAsync(object prepared, CancellationToken token)
        {
            var result = await writer.WriteAsync(prepared, token);
            return result.IsFailure ? result.Error : new AssistantActionWriteResult(result.Value.Value, result.Value.Reference);
        }
    }
}
