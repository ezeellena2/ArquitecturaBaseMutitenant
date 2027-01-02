using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

/// <summary>Guarda los datos de las personas con el servicio de la pantalla. No tiene adaptador MCP: no salen por ese canal.</summary>
internal sealed class FormPersonDataActionWriter(IFormPersonDataService service) : IAssistantActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } =
    [
        "POST api/organization/forms/person-data",
        "PUT api/organization/forms/person-data/{id}",
        "PUT api/organization/forms/person-data/members/{memberId}",
    ];

    public async Task<Result<AssistantActionWriteResult>> WriteAsync(object request, CancellationToken ct)
    {
        switch (request)
        {
            case CreateFormPersonDataRequest create:
                var created = await service.CreateAsync(create, ct);
                return created.IsFailure ? created.Error : Receipt(FormPersonDataReceipts.Created, created.Value.Id);
            case UpdateFormPersonDataRequest update:
                var updated = await service.UpdateAsync(update, ct);
                return updated.IsFailure ? updated.Error : Receipt(FormPersonDataReceipts.Edited, update.Id);
            case UpdateMemberPersonDataRequest values:
                var saved = await service.UpdateMemberAsync(values, ct);
                return saved.IsFailure ? saved.Error : Receipt(FormPersonDataReceipts.Values, values.MemberId);
            default:
                throw new InvalidOperationException("Unknown person data save request.");
        }
    }

    private static AssistantActionWriteResult Receipt(string kind, Guid targetId) =>
        AssistantActionWriteResult.FromReceipt(FormPersonDataReceipts.Saved(kind, targetId));
}
