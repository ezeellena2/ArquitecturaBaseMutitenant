using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

/// <summary>
/// Guarda por MCP los cambios de carpetas con los mismos servicios que la pantalla: las reglas y los permisos no se repiten acá.
/// </summary>
internal sealed class FormFolderMcpWriter(
    IFormFolderService folders,
    IFormFolderAssignmentService assignments) : IMcpActionWriter
{
    private readonly IFormFolderService _folders = folders;
    private readonly FormFolderActionWriter _writer = new(folders, assignments);

    public IReadOnlyList<string> SaveRoutes => [.. _writer.SaveRoutes, "DELETE api/organization/forms/folders/{id}"];

    public async Task<Result<McpActionWriteResult>> WriteAsync(object request, CancellationToken ct)
    {
        if (request is DeleteFormFolderRequest remove) return await RemoveAsync(remove, ct);
        var result = await _writer.ApplyAsync(request, ct);
        return result.IsFailure ? result.Error : new McpActionWriteResult(result.Value.Value, result.Value.Reference);
    }

    private async Task<Result<McpActionWriteResult>> RemoveAsync(DeleteFormFolderRequest request, CancellationToken ct)
    {
        var deleted = await _folders.DeleteAsync(request, ct);
        return deleted.IsFailure ? deleted.Error : new McpActionWriteResult(new { removed = true });
    }
}
