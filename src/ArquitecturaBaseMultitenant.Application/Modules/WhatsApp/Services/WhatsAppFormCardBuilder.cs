using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Enriquece en lote las tarjetas de respuestas guardadas en una página de mensajes del chat usando <see cref="IStructuredRecordSource"/>,
/// sin N+1 y respetando los permisos de quien consulta (E14, §6.8 y B10).
/// </summary>
internal sealed class WhatsAppFormCardBuilder(
    IWhatsAppConversationReader reader,
    IStructuredRecordSource recordSource)
{
    internal async Task<PagedResult<WhatsAppChatMessageResponse>> EnrichPageAsync(
        PagedResult<WhatsAppChatMessageResponse> page,
        CancellationToken ct)
    {
        var enriched = await EnrichItemsAsync(page.Items, ct);
        return ReferenceEquals(enriched, page.Items) ? page : page.WithItems(enriched);
    }

    internal async Task<WhatsAppChatMessageResponse> EnrichMessageAsync(
        WhatsAppChatMessageResponse message,
        CancellationToken ct) =>
        (await EnrichItemsAsync([message], ct))[0];

    private async Task<IReadOnlyList<WhatsAppChatMessageResponse>> EnrichItemsAsync(
        IReadOnlyList<WhatsAppChatMessageResponse> items,
        CancellationToken ct)
    {
        Guid[] savedSessionIds =
        [
            .. items
                .Where(m => m.Direction == WhatsAppMessageDirection.Inbound
                    && m.Form is { State: WhatsAppMessageFormState.Saved, SessionId: not null })
                .Select(m => m.Form!.SessionId!.Value)
                .Distinct(),
        ];

        if (savedSessionIds.Length == 0)
        {
            return items;
        }

        var sessionRecords = await reader.ListSessionRecordIdsAsync(savedSessionIds, ct);
        if (sessionRecords.Count == 0)
        {
            return items;
        }

        Guid[] recordIds = [.. sessionRecords.Values.Distinct()];
        var cards = await recordSource.ReadAsync(recordIds, CultureInfo.CurrentUICulture.Name, ct);
        if (cards.Count == 0)
        {
            return items;
        }

        var cardsByRecordId = cards.ToDictionary(card => card.RecordId);
        var result = new List<WhatsAppChatMessageResponse>(items.Count);
        foreach (var item in items)
        {
            if (item.Direction == WhatsAppMessageDirection.Inbound
                && item.Form is { State: WhatsAppMessageFormState.Saved, SessionId: { } sessionId } currentForm
                && sessionRecords.TryGetValue(sessionId, out var recordId)
                && cardsByRecordId.TryGetValue(recordId, out var card))
            {
                result.Add(item with
                {
                    Form = ToSavedCard(sessionId, card, currentForm.VersionNumber, currentForm.ErrorCode),
                });
            }
            else
            {
                result.Add(item);
            }
        }

        return result;
    }

    internal static WhatsAppChatMessageFormResponse ToSavedCard(
        Guid sessionId,
        StructuredRecordCard card,
        int? fallbackVersionNumber = null,
        string? errorCode = null) =>
        new(
            SessionId: sessionId,
            FormName: card.FormName,
            VersionNumber: card.VersionNumber ?? fallbackVersionNumber,
            State: WhatsAppMessageFormState.Saved,
            ErrorCode: errorCode,
            ErrorFieldLabel: null,
            DisplayNumber: card.DisplayNumber,
            Values: card.CanReadValues && card.Values is not null
                ? [.. card.Values.Select(ToFormValueResponse)]
                : null,
            CanReadValues: card.CanReadValues)
        {
            FormId = card.CanReadValues ? card.DefinitionId : null,
            RecordId = card.CanReadValues && card.DefinitionId is not null ? card.RecordId : null,
            Files = card.CanReadValues ? card.Files : null,
        };

    internal static WhatsAppFormValueResponse ToFormValueResponse(StructuredRecordCardValue value)
    {
        var type = value.Type switch
        {
            StructuredQuestionType.ShortText or StructuredQuestionType.Email => WhatsAppFormValueType.ShortText,
            StructuredQuestionType.LongText => WhatsAppFormValueType.LongText,
            StructuredQuestionType.Number => WhatsAppFormValueType.Number,
            StructuredQuestionType.Date => WhatsAppFormValueType.Date,
            StructuredQuestionType.YesNo => WhatsAppFormValueType.YesNo,
            StructuredQuestionType.Choice => WhatsAppFormValueType.Choice,
            StructuredQuestionType.Photo => WhatsAppFormValueType.Photo,
            StructuredQuestionType.Document => WhatsAppFormValueType.Document,
            StructuredQuestionType.Calculation => WhatsAppFormValueType.Calculation,
            StructuredQuestionType.Rows => WhatsAppFormValueType.Rows,
            _ => WhatsAppFormValueType.MultiChoice,
        };

        if (type is WhatsAppFormValueType.Photo or WhatsAppFormValueType.Document)
        {
            return new WhatsAppFormValueResponse(value.FieldId, value.Label, type, null, null, null, null);
        }

        JsonElement? jsonValue = value.Type is StructuredQuestionType.MultiChoice or StructuredQuestionType.Rows
            ? value.Values is { Count: > 0 } list ? JsonSerializer.SerializeToElement(list) : null
            : value.Value is { } text ? JsonSerializer.SerializeToElement(text) : null;

        return new WhatsAppFormValueResponse(
            value.FieldId,
            value.Label,
            type,
            jsonValue,
            value.CatalogName,
            value.Code,
            value.Detail);
    }
}
