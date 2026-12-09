using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Mcp;

/// <summary>Las escrituras idempotentes guardan una referencia técnica de la operación, sin la respuesta MCP.</summary>
internal sealed record McpActionWriteResult(object Value, IdempotentReference? Reference = null)
{
    internal static Result<McpActionWriteResult> Of<T>(Result<T> result) where T : notnull =>
        result.IsFailure ? result.Error : new McpActionWriteResult(result.Value);

    internal static McpActionWriteResult FromReceipt(IdempotentReplayResponse receipt) =>
        new(receipt.ResponseValue ?? throw new InvalidOperationException("An MCP write receipt requires a response."), receipt.Reference);
}
