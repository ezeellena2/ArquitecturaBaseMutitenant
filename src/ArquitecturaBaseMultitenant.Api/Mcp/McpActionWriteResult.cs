using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Mcp;

/// <summary>Las escrituras idempotentes guardan una referencia técnica de la operación, sin la respuesta MCP.</summary>
internal sealed record McpActionWriteResult(object Value, IdempotentReference? Reference = null)
{
    internal const string Role = "mcp.role";
    internal const string Invitation = "mcp.invitation";
    internal const string MemberRemoval = "mcp.member-removal";

    internal static Result<McpActionWriteResult> Of<T>(Result<T> result) where T : notnull =>
        result.IsFailure ? result.Error : new McpActionWriteResult(result.Value);

    internal static McpActionWriteResult FromReference(IdempotentReference reference) =>
        new(reference.Kind switch
        {
            Role => new { id = reference.Id },
            Invitation => new { invitationId = reference.Id },
            MemberRemoval => new { removed = true },
            _ => throw new InvalidOperationException("Unknown MCP write reference."),
        }, reference);
}
