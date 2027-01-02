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
using ArquitecturaBaseMultitenant.Domain.Tenancy;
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
            var (step, mixed) = await DecideAsync(context, burst.Manual, ct);
            if (step == WhatsAppPersonStep.None) return false;
            var applied = await unitOfWork.ExecuteInTransactionAsync(token => writer.ApplyAsync(burst, context, step, mixed, token), CommitPolicy.OnSuccess, ct);
            return applied.IsSuccess && applied.Value;
        });

    public Task<Result> ConsumeAsync(AskWhatsAppPersonQuestion message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "AskWhatsAppPersonQuestion", async () =>
        {
            if (message.TenantId is not { } organization) return Result.Success();
            if (message.MessageId is not { } messageId) return await RearmAsync(organization, message.ChatId, ct);
            if (await questions.FindAsync(message.ChatId, messageId, ct) is not { } waiting) return await AskLateAsync(message, messageId, ct);
            if (waiting.ConsolidatedAtUtc is not null)
                return await unitOfWork.ExecuteInTransactionAsync(token => writer.FinishAsync(message.ChatId, messageId, token), CommitPolicy.OnSuccess, ct);
            // Sin sus referencias no se puede preguntar: se cierra sin decir nada y sigue la próxima.
            var admitted = WhatsAppPersonQuestionWriter.Read(waiting) is not { } question ? AccessErrors.Wrong
                : await accounts.RunForLinkedAccountAsync<WhatsAppLinkedQuestionRequester, LinkedPersonTurn>(question.Grant.UserId,
                    (requester, token) => requester.AskAsync(question.Grant, messageId, token, question.Selection, question.Messages), ct);
            if (admitted.IsFailure && admitted.Error == LinkedPersonErrors.Busy)
                return await unitOfWork.ExecuteInTransactionAsync(token => writer.WaitAsync(message, messageId, token), CommitPolicy.OnSuccess, ct);
            WhatsAppPersonOutcome? outcome = admitted.IsSuccess ? null : admitted.Error.Code switch
            {
                LinkedPersonErrors.DailyLimitCode => WhatsAppPersonOutcome.DailyLimit,
                LinkedPersonErrors.MonthlyLimitCode => WhatsAppPersonOutcome.MonthlyLimit,
                LinkedPersonErrors.UnavailableCode => WhatsAppPersonOutcome.Failed,
                _ => null,
            };
            return await unitOfWork.ExecuteInTransactionAsync(token => writer.SettleAsync(message, messageId, outcome,
                admitted.IsFailure ? admitted.Error : null, token), CommitPolicy.OnSuccess, ct);
        });

    public Task<Result> ConsumeAsync(DeliverWhatsAppPersonAnswer message, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "DeliverWhatsAppPersonAnswer", async () =>
        {
            if (message.TenantId is not { } organization) return Result.Success();
            var receipt = message.Receipt(organization);
            var (outcome, answer) = message.Removed ? default : await questions.ReadAnswerAsync(receipt, ct);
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

    /// <summary>
    /// Un audio que se transcribió tarde no tiene pregunta anotada todavía. Si el chat tiene otra ráfaga por atender, la espera: puede
    /// llevárselo junto con lo suyo.
    /// </summary>
    private async Task<Result> AskLateAsync(AskWhatsAppPersonQuestion message, Guid messageId, CancellationToken ct)
    {
        if (await contexts.ReadLateAsync(message.ChatId, messageId, ct) is not { } context) return Result.Success();
        (WhatsAppPersonStep Step, bool Mixed)? decided = context.Chat.HasAssistantBurstDue ? null
            : await DecideAsync(context, context.Chat.AttentionMode == WhatsAppAttentionMode.Person, ct);
        return await unitOfWork.ExecuteInTransactionAsync(token => writer.ApplyLateAsync(message, context, decided, token), CommitPolicy.OnSuccess, ct);
    }

    private Task<Result> RearmAsync(Guid organization, Guid chatId, CancellationToken ct) => unitOfWork.ExecuteInTransactionAsync(async token =>
    {
        if (await writer.RearmAsync(chatId, token) is not { } dueAtUtc) return Result.Success();
        var delay = dueAtUtc - clock.GetUtcNow().UtcDateTime;
        await turns.TrySendAsync((id, lane) => new RunWhatsAppAssistantTurns(organization, id, lane),
            delay > TimeSpan.Zero ? delay : TimeSpan.Zero, token);
        return Result.Success();
    }, CommitPolicy.OnSuccess, ct);

    /// <summary>Mixed: además de la consulta hay otra cosa, que su Asistente no hace y queda sin contestar.</summary>
    private async Task<(WhatsAppPersonStep Step, bool Mixed)> DecideAsync(WhatsAppPersonContext context, bool manual, CancellationToken ct)
    {
        if (context.Access.Grant is null)
        {
            if (context.ConsentNoticed) return (WhatsAppPersonStep.None, false);
            // A Internos lo atienden personas y esta todavía no lo permitió: su mensaje no se lee con IA. El aviso es fijo.
            return (manual || await AsksAsync(context, ct) ? WhatsAppPersonStep.Consent : WhatsAppPersonStep.None, false);
        }
        if (context.Access.Attended)
            return (!context.AttendedNoticed && await AsksAsync(context, ct) ? WhatsAppPersonStep.Attended : WhatsAppPersonStep.None, false);
        if (context.Reminder is not null) return (WhatsAppPersonStep.Remind, false);
        if (context.ExpectsChange || context is { Selection: not null, Burst.Count: 1 }) return (WhatsAppPersonStep.Ask, false);
        return await ClassifyAsync(context, ct) switch
        {
            LinkedPersonIntent.Question => (WhatsAppPersonStep.Ask, false),
            LinkedPersonIntent.Mixed => (WhatsAppPersonStep.Ask, true),
            LinkedPersonIntent.Unclear when context.FollowsAnswer => (WhatsAppPersonStep.Ask, false),
            _ => (WhatsAppPersonStep.None, false),
        };
    }

    private async Task<bool> AsksAsync(WhatsAppPersonContext context, CancellationToken ct) =>
        await ClassifyAsync(context, ct) is LinkedPersonIntent.Question or LinkedPersonIntent.Mixed;

    private async Task<LinkedPersonIntent> ClassifyAsync(WhatsAppPersonContext context, CancellationToken ct)
    {
        if (classifiers.SingleOrDefault() is not { } classifier) return LinkedPersonIntent.Other;
        var intent = await classifier.ClassifyAsync(new(context.Trigger.Id, context.Chat.ChannelId, context.Chat.Id, context.History, context.Burst.Count), ct);
        return intent.IsSuccess ? intent.Value : LinkedPersonIntent.Other;
    }
}
