using ArquitecturaBaseMultitenant.Api.Contracts.Account;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Controllers;

public sealed partial class PersonalWhatsAppController
{
    [HttpGet("chats")]
    [ProducesResponseType<PagedResult<PersonalWhatsAppChatResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListChats([FromQuery] PersonalWhatsAppChatsHttpQuery query, CancellationToken ct) =>
        (await accountChats.ListAsync(new PersonalWhatsAppChatListRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
        }, ct)).ToActionResult(this);

    [HttpPost("chats/{linkId:guid}/code")]
    [Idempotent]
    [ProducesResponseType<RequestLoginCodeResponse>(202)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    public async Task<IActionResult> SendChatLinkCode([FromRoute] Guid linkId, CancellationToken ct) =>
        (await chatLinks.SendCodeAsync(linkId, ct)).ToAcceptedResult(this);

    [HttpPost("chats/{linkId:guid}/link")]
    [Idempotent]
    [ProducesResponseType<PersonalWhatsAppChatResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    public async Task<IActionResult> LinkChat([FromRoute] Guid linkId, [FromBody] VerifyLoginMethodHttpRequest request, CancellationToken ct) =>
        (await chatLinks.LinkAsync(linkId, new VerifyPersonalWhatsAppChatRequest(request.Code), ct)).ToActionResult(this);
}
