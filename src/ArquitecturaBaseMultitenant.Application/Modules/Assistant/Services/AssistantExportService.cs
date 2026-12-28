using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Exporta una conversación propia. Mira a quién ya no se puede nombrar antes y después de leer los mensajes, porque alguien puede darse de
/// baja en el medio.
/// </summary>
internal sealed class AssistantExportService(ICurrentUser user, AssistantConversationPolicy policy, IAssistantConversationReader reader,
    IAssistantExportRenderer renderer, IRequestValidator validator, TimeProvider clock, ILogger<AssistantExportService> logger) : IAssistantExportService
{
    public Task<Result<AssistantFileResponse>> ExportAsync(Guid id, AssistantExportFormat? format, CancellationToken ct) =>
        OperationLog.RunAsync<AssistantFileResponse>(logger, clock, "AssistantConversationExport", async () =>
        {
            if (await validator.ValidateAsync(new AssistantExportRequest(format), ct) is { } invalid) return invalid;
            var allowed = await policy.AuthorizeAsync(ct);
            if (allowed.IsFailure) return allowed.Error;
            var conversation = await reader.FindByIdAsync(user.UserId!.Value, user.Access!.Value, id, ct);
            if (conversation is null) return AssistantErrors.ConversationNotFound;
            // 0064 §6: lo que esta versión no sabe leer no se exporta, como su GET; la conversación se puede borrar.
            if (!conversation.Available) return AssistantErrors.ConversationUnavailable;
            var subjects = await reader.ListConversationAllSubjectsAsync(user.UserId.Value, user.Access.Value, id, ct);
            var privacy = await policy.InspectAllSubjectsAsync(user.UserId.Value, user.Access.Value, conversation.IsSaved, subjects, ct);
            if (privacy.IsFailure) return privacy.Error;
            var messages = new List<AssistantMessageResponse>();
            string? cursor = null;
            do
            {
                var page = await reader.ListMessagesAsync(user.UserId.Value, user.Access.Value, id, new AssistantMessageListRequest(cursor, 100), ct);
                messages.AddRange(page.Items);
                cursor = page.NextCursor;
            } while (cursor is not null);
            var filtered = await policy.FilterHistoryLinksAsync(messages, ct);
            if (filtered.IsFailure) return filtered.Error;
            allowed = await policy.AuthorizeAsync(ct);
            if (allowed.IsFailure) return allowed.Error;
            if (await reader.FindByIdAsync(user.UserId.Value, user.Access.Value, id, ct) is null) return AssistantErrors.ConversationNotFound;
            // Alguien pudo darse de baja, o quedar sin su invitación, mientras se leían los mensajes: a quién tapar sale de lo último.
            subjects = await reader.ListConversationAllSubjectsAsync(user.UserId.Value, user.Access.Value, id, ct);
            privacy = await policy.InspectAllSubjectsAsync(user.UserId.Value, user.Access.Value, conversation.IsSaved, subjects, ct);
            if (privacy.IsFailure) return privacy.Error;
            if (privacy.Value.Deleted.Count > 0) conversation = conversation with { HasDeletedAccount = true };
            var redaction = new AssistantExportRedaction(
                await reader.ListSubjectLabelsAsync(user.UserId.Value, user.Access.Value, id, privacy.Value.Deleted, ct),
                await reader.ListSubjectLabelsAsync(user.UserId.Value, user.Access.Value, id, privacy.Value.EndedInvitations, ct));
            var screenNames = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var key in filtered.Value.Select(message => message.Context?.Screen).OfType<string>().Distinct(StringComparer.Ordinal))
            {
                if (policy.ScreenDisplayName(user.Access.Value, key, CultureInfo.CurrentUICulture) is { } display)
                    screenNames[key] = display;
            }
            return renderer.Render(conversation, filtered.Value, format ?? AssistantExportFormat.Markdown, redaction, screenNames);
        });
}
