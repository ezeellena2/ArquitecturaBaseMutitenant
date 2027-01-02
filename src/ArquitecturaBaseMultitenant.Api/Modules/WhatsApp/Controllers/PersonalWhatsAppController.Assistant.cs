using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Controllers;

/// <summary>«Tu Asistente por WhatsApp» de un chat propio. Sirve también con el chat sin vincular, para saber qué falta.</summary>
public sealed partial class PersonalWhatsAppController
{
    [HttpGet("conversations/{id:guid}/assistant")]
    [ProducesResponseType<PersonalWhatsAppAssistantConsentResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetAssistant([FromRoute] Guid id, CancellationToken cancellationToken) =>
        (await assistantStates.GetLinkAsync(id, cancellationToken)).ToActionResult(this);

    [HttpPut("conversations/{id:guid}/assistant")]
    [ProducesResponseType<PersonalWhatsAppAssistantConsentResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> UpdateAssistant([FromRoute] Guid id, [FromBody] UpdateWhatsAppAssistantLinkHttpRequest request,
        CancellationToken cancellationToken)
    {
        var saved = await assistantConsent.UpdateLinkAsync(id, new UpdateWhatsAppAssistantLinkRequest(request.Allowed, request.NoticeVersion),
            cancellationToken);
        return saved.IsFailure ? saved.ToActionResult(this) : (await assistantStates.GetLinkAsync(id, cancellationToken)).ToActionResult(this);
    }
}
