using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk;

/// <summary>Guarda lo que una persona confirmó con el botón de su canal, con el servicio de la pantalla y su mismo comprobante.</summary>
internal sealed class HelpdeskThreadActionWriter(IHelpdeskConversationService conversation, IHelpdeskJoinService joins) : IAssistantActionWriter
{
    public IReadOnlyList<string> SaveRoutes { get; } =
    [
        "POST api/organization/helpdesk/requests/{id}/replies",
        "POST api/organization/helpdesk/requests/{id}/confirmation",
        "POST api/organization/helpdesk/requests/{id}/joins",
    ];

    public async Task<Result<AssistantActionWriteResult>> WriteAsync(object request, CancellationToken cancellationToken)
    {
        if (request is not HelpdeskThreadActionRequest thread) throw new InvalidOperationException("Unknown helpdesk save request.");
        var saved = thread.Body switch
        {
            HelpdeskReplyRequest reply => IdOf(await conversation.ReplyAsync(thread.RequestId, reply, cancellationToken)),
            HelpdeskConfirmationRequest confirmation => await conversation.ConfirmAsync(thread.RequestId, confirmation, cancellationToken),
            HelpdeskJoinRequest join => IdOf(await joins.JoinAsync(thread.RequestId, join, cancellationToken)),
            _ => throw new InvalidOperationException("Unknown helpdesk save request."),
        };
        return saved.IsFailure ? saved.Error : HelpdeskMessageReceipts.Saved(thread.RequestId, saved.Value);
    }

    private static Result<Guid> IdOf(Result<HelpdeskMessageResponse> saved) => saved.IsFailure ? saved.Error : saved.Value.Id;
}
