using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// La IA se espera siempre fuera de la transacción, y cada paso relee el chat bajo su bloqueo. La pregunta entra como la cuenta del chat,
/// con sus permisos de ese momento. El texto no pasa por la cola ni queda en el chat.
/// </summary>
internal sealed class WhatsAppPersonQuestionService(WhatsAppPersonContextResolver contexts, IEnumerable<ILinkedPersonClassifier> classifiers,
    ILinkedAccountScope accounts, WhatsAppPersonQuestionWriter writer, WhatsAppPersonQuestionResolver questions, ITenantScope organizations,
    IOrganizationTurnQueue turns, IMessageQueue queue, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<WhatsAppPersonQuestionService> logger)
    : IWhatsAppPersonQuestionService
{
    public Task<bool> TryTakeBurstAsync(WhatsAppChat chat, RunWhatsAppAssistantTurn burst, CancellationToken ct) =>
        OperationLog.RunValueAsync(logger, clock, "TakeWhatsAppPersonBurst", async () =>
        {
            if (await contexts.ReadAsync(chat, burst.MessageId, ct) is not { } context) return false;
            var step = await DecideAsync(context, burst, ct);
            if (step == WhatsAppPersonStep.None) return false;
            var applied = await unitOfWork.ExecuteInTransactionAsync(token => writer.ApplyAsync(burst, context, step, token), CommitPolicy.OnSuccess, ct);
            return applied.IsSuccess && applied.Value;
        });

    public Task<Result> ConsumeAsync(AskWhatsAppPersonQuestion message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AskWhatsAppPersonQuestion", async () =>
        {
            if (message.TenantId is not { } organization) return Result.Success();
            if (message.MessageId is not { } messageId) return await RearmAsync(organization, message.ChatId, ct);
            if (await questions.FindAsync(message.ChatId, messageId, ct) is not { } question) return Result.Success();
            var admitted = await accounts.RunForLinkedAccountAsync<WhatsAppLinkedQuestionRequester, LinkedPersonTurn>(question.Grant.UserId,
                (requester, token) => requester.AskAsync(question.Grant, messageId, token, question.Selection), ct);
            // La anterior se sigue contestando: su cierre despierta a esta, que queda anotada en el chat.
            if (admitted.IsFailure && admitted.Error == LinkedPersonErrors.Busy) return Result.Success();
            WhatsAppPersonOutcome? outcome = admitted.IsSuccess ? null : admitted.Error.Code switch
            {
                LinkedPersonErrors.DailyLimitCode => WhatsAppPersonOutcome.DailyLimit,
                LinkedPersonErrors.MonthlyLimitCode => WhatsAppPersonOutcome.MonthlyLimit,
                LinkedPersonErrors.UnavailableCode => WhatsAppPersonOutcome.Failed,
                _ => null,
            };
            return await unitOfWork.ExecuteInTransactionAsync(token => writer.SettleAsync(message.ChatId, messageId, outcome,
                admitted.IsFailure ? admitted.Error : null, token), CommitPolicy.OnSuccess, ct);
        });

    public Task<Result> ConsumeAsync(DeliverWhatsAppPersonAnswer message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "DeliverWhatsAppPersonAnswer", async () =>
        {
            if (message.TenantId is not { } organization) return Result.Success();
            var receipt = message.Receipt(organization);
            var (outcome, answer) = await questions.ReadAnswerAsync(receipt, ct);
            return await unitOfWork.ExecuteInTransactionAsync(token => writer.DeliverAsync(receipt, outcome, answer, token), CommitPolicy.OnSuccess, ct);
        });

    public Task<Result> ConsumeAsync(ResumeWhatsAppPersonQuestion message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "ResumeWhatsAppPersonQuestion", async () =>
        {
            using var entered = organizations.Enter(message.OrganizationId);
            return await unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                await queue.SendAsync(new AskWhatsAppPersonQuestion(message.OrganizationId, message.ChatId, null), token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });

    private Task<Result> RearmAsync(Guid organization, Guid chatId, CancellationToken ct) => unitOfWork.ExecuteInTransactionAsync(async token =>
    {
        if (await writer.RearmAsync(chatId, token) is not { } dueAtUtc) return Result.Success();
        var delay = dueAtUtc - clock.GetUtcNow().UtcDateTime;
        await turns.TrySendAsync((id, lane) => new RunWhatsAppAssistantTurns(organization, id, lane),
            delay > TimeSpan.Zero ? delay : TimeSpan.Zero, token);
        return Result.Success();
    }, CommitPolicy.OnSuccess, ct);

    private async Task<WhatsAppPersonStep> DecideAsync(WhatsAppPersonContext context, RunWhatsAppAssistantTurn burst, CancellationToken ct)
    {
        if (context.Access.Grant is null)
        {
            if (context.ConsentNoticed) return WhatsAppPersonStep.None;
            // A Internos lo atienden personas y esta todavía no lo permitió: su mensaje no se lee con IA. El aviso es fijo.
            if (burst.Manual) return WhatsAppPersonStep.Consent;
            return await ClassifyAsync(context, ct) == LinkedPersonIntent.Question ? WhatsAppPersonStep.Consent : WhatsAppPersonStep.None;
        }
        if (context.Access.Attended)
            return !context.AttendedNoticed && await ClassifyAsync(context, ct) == LinkedPersonIntent.Question
                ? WhatsAppPersonStep.Attended : WhatsAppPersonStep.None;
        if (context.Selection is not null) return WhatsAppPersonStep.Ask;
        return await ClassifyAsync(context, ct) switch
        {
            LinkedPersonIntent.Question => WhatsAppPersonStep.Ask,
            LinkedPersonIntent.Unclear when context.FollowsAnswer => WhatsAppPersonStep.Ask,
            _ => WhatsAppPersonStep.None,
        };
    }

    private async Task<LinkedPersonIntent> ClassifyAsync(WhatsAppPersonContext context, CancellationToken ct)
    {
        if (classifiers.SingleOrDefault() is not { } classifier) return LinkedPersonIntent.Other;
        var intent = await classifier.ClassifyAsync(new(context.Trigger.Id, context.Chat.ChannelId, context.Chat.Id, context.History), ct);
        return intent.IsSuccess ? intent.Value : LinkedPersonIntent.Other;
    }
}
