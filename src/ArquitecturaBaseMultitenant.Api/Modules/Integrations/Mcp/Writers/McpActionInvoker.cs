using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.AssistantActions;
using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;

/// <summary>Traduce argumentos y clave de MCP al guardado compartido del servidor.</summary>
internal sealed class McpActionInvoker(IEnumerable<IMcpActionWriter> writers, ActionSaveInvoker invoker, ICurrentUser currentUser,
    ITenantContext tenant)
{
    internal async Task<Result<object>> InvokeAsync(IAssistantActionSource source, AssistantActionDefinition action, string toolName,
        JsonElement arguments, ICapabilityCaller caller, CancellationToken ct)
    {
        if (source is not IAssistantActionSaveSource save || DestinationOf(action, caller) is not { } destination)
            return CapabilityErrors.NotAvailable;

        var input = McpActionArguments.Parse(action, arguments);
        if (input.IsFailure) return input.Error;
        var request = input.Value.Key is { } key
            ? new IdempotentRequest(key, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(arguments.GetRawText()))), $"mcp:{toolName}")
            : null;
        return await invoker.InvokeAsync(save, destination, input.Value.Draft, input.Value.Version, caller, request, ct);
    }

    /// <summary>Guarda lo que la persona confirmó en la vista, con el mismo escritor y el mismo comprobante que la herramienta directa.</summary>
    internal async Task<Result<AssistantActionSaved>> ConfirmAsync(IAssistantActionSaveSource source, AssistantActionResolution confirmed,
        IdempotentRequest? request, ICapabilityCaller caller, CancellationToken ct) =>
        DestinationOf(confirmed.Action, caller) is { } destination
            ? await invoker.InvokeAsync(source, destination, confirmed, caller, request, ct) : CapabilityErrors.NotAvailable;

    /// <summary>El comprobante de una confirmación que ya se guardó, sin volver a escribir.</summary>
    internal Task<Result<AssistantActionSaved?>> RecoverAsync(AssistantActionResolution confirmed, IdempotentRequest request,
        ICapabilityCaller caller, CancellationToken ct) => invoker.RecoverAsync(confirmed, caller, request, ct);

    private ActionSaveInvoker.Destination? DestinationOf(AssistantActionDefinition action, ICapabilityCaller caller)
    {
        var writer = writers.SingleOrDefault(candidate => candidate.SaveRoutes.Contains(action.SaveRoute, StringComparer.Ordinal));
        return writer is null || caller.Channel != CapabilityChannel.Mcp || currentUser.IntegrationCredentialId is null || tenant.TenantId is null
            ? null : new ActionSaveInvoker.Destination(writer.SaveRoutes, WriteAsync);

        async Task<Result<AssistantActionWriteResult>> WriteAsync(object prepared, CancellationToken token)
        {
            var result = await writer.WriteAsync(prepared, token);
            return result.IsFailure ? result.Error : new AssistantActionWriteResult(result.Value.Value, result.Value.Reference);
        }
    }
}
