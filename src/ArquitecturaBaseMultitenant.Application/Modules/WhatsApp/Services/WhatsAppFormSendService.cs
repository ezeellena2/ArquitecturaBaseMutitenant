using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Lista los formularios publicados para el destinatario de una conversación de Clientes o Internos y encola el envío interactivo de un
/// Flow en una única transacción sin llamar a Meta (E14, §6.6, H33 y B8).
/// </summary>
internal sealed class WhatsAppFormSendService(
    IStructuredFormSource formSource,
    IWhatsAppFlowBindingReader bindings,
    WhatsAppRecipientCultureResolver cultureResolver,
    WhatsAppFormSendPolicy sendPolicy,
    WhatsAppFormIssuer issuer,
    IRequestValidator validator,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<WhatsAppFormSendService> logger) : IWhatsAppFormSendService
{
    public Task<Result<WhatsAppSendableFormsResponse>> ListFormsAsync(
        WhatsAppInbox inbox,
        Guid conversationId,
        WhatsAppSendableFormListRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<WhatsAppSendableFormsResponse>(logger, clock, "WhatsAppConversationListForms", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;

            if (await sendPolicy.FindConversationAsync(inbox, conversationId, cancellationToken) is not { } row)
            {
                return WhatsAppErrors.ConversationNotFound;
            }

            var culture = await cultureResolver.ResolveAsync(inbox, row.MemberUserId, row.WaId, cancellationToken);
            if (!await formSource.IsAvailableAsync(cancellationToken))
            {
                return new WhatsAppSendableFormsResponse(false, null, culture, PagedResult.Empty<WhatsAppFormChoiceResponse>(request));
            }

            var (blocker, recipient) = await sendPolicy.EvaluateForListAsync(inbox, row, cancellationToken);
            if (blocker is not null)
            {
                return new WhatsAppSendableFormsResponse(
                    false,
                    WhatsAppFormSendPolicy.ReasonText(blocker),
                    culture,
                    PagedResult.Empty<WhatsAppFormChoiceResponse>(request));
            }

            var sendablePage = await formSource.ListSendableAsync(recipient!, request, cancellationToken);
            if (sendablePage.TotalCount == 0)
            {
                return new WhatsAppSendableFormsResponse(
                    false,
                    WhatsAppTexts.Get("WhatsApp.Chat.FormUnavailable"),
                    culture,
                    PagedResult.Empty<WhatsAppFormChoiceResponse>(request));
            }

            var mapped = new List<WhatsAppFormChoiceResponse>(sendablePage.Items.Count);
            var wabaId = row.ChannelWabaId ?? string.Empty;
            var publishedVersions = await bindings.ListPublishedVersionIdsAsync(
                [.. sendablePage.Items.Where(item => !item.AppOnly).Select(item => item.VersionId)],
                wabaId,
                cancellationToken);
            foreach (var choice in sendablePage.Items)
            {
                if (choice.AppOnly && !choice.PublishedWithoutNumber)
                {
                    mapped.Add(new WhatsAppAppOnlyFormResponse(choice.DefinitionId, choice.Name, choice.Prefix));
                    continue;
                }

                var problems = new List<WhatsAppFormOfferProblemResponse>(choice.OfferProblems.Count + 1);
                foreach (var problem in choice.OfferProblems)
                {
                    problems.Add(new WhatsAppFormOfferProblemResponse(problem.FieldId, problem.Label, problem.Code, problem.MinSelections,
                        problem.MaxOptions, problem.DataName));
                }

                if (choice.PublishedWithoutNumber || wabaId.Length == 0 || !publishedVersions.Contains(choice.VersionId))
                {
                    problems.Add(new WhatsAppFormOfferProblemResponse(null, null, WhatsAppErrors.FlowNotPublishedForNumberCode, null, null));
                }

                var counts = choice.OptionCounts
                    .Select(count => new WhatsAppFormOptionCountResponse(count.FieldId, count.Label, count.Count))
                    .ToArray();

                mapped.Add(new WhatsAppSendableFormResponse(
                    choice.DefinitionId,
                    choice.VersionId,
                    choice.VersionNumber,
                    choice.Name,
                    choice.Prefix,
                    choice.QuestionCount,
                    counts,
                    problems));
            }

            return new WhatsAppSendableFormsResponse(true, null, culture, sendablePage.WithItems(mapped));
        });

    public Task<Result<SendWhatsAppFormResponse>> SendFormAsync(
        WhatsAppInbox inbox,
        Guid conversationId,
        SendWhatsAppFormRequest request,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync<SendWhatsAppFormResponse>(logger, clock, "WhatsAppConversationSendForm", async () =>
        {
            if (await validator.ValidateAsync(request, cancellationToken) is { } invalid) return invalid;

            return await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var locked = await issuer.LockAndVerifyAsync(inbox, conversationId, ct);
                if (locked.IsFailure)
                {
                    return locked.Error;
                }

                if (!await formSource.IsAvailableAsync(ct))
                {
                    return WhatsAppErrors.ChatFormUnavailable;
                }

                var sendable = await formSource.FindSendableAsync(
                    locked.Value.Verified.Recipient,
                    request.DefinitionId!.Value,
                    request.VersionId!.Value,
                    ct);
                if (sendable is null)
                {
                    return WhatsAppErrors.ChatFormUnavailable;
                }

                if (sendable.Version.AppOnly)
                    return sendable.Version.PublishedWithoutNumber ? WhatsAppErrors.FlowNotPublishedForNumber : WhatsAppErrors.ChatFormUnavailable;

                if (sendable.Problems.Count > 0)
                {
                    return OfferProblemError(sendable.Problems[0]);
                }

                var binding = await bindings.FindPublishedAsync(
                    sendable.Version.VersionId,
                    locked.Value.Verified.Channel.WabaId,
                    ct);
                if (binding is null)
                {
                    return WhatsAppErrors.FlowNotPublishedForNumber;
                }

                var culture = await cultureResolver.ResolveAsync(inbox, locked.Value.Chat.MemberUserId, locked.Value.Chat.WaId, ct);
                return await issuer.CommitAsync(locked.Value, sendable, binding, culture, request.Text, ct);
            }, CommitPolicy.OnSuccess, cancellationToken);
        });

    // Con RecipientDataMissing, el dato que le falta a quien lo recibe va en el problema; las opciones, nunca.
    private static Error OfferProblemError(StructuredOfferProblem problem) =>
        Error.Conflict(problem.Code, "The form offer cannot be sent.", problem.DataName is { } dataName
            ? new Dictionary<string, object?> { [StructuredOfferProblem.DataNameKey] = dataName }
            : null);
}
