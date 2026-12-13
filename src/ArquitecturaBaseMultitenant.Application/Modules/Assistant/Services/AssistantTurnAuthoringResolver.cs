using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantTurnAuthoringResolver(IAssistantAttachmentContentReader attachments, ICurrentUser user,
    ICapabilityReadOnlyScope readOnly, IAssistantAttachmentRepository attachmentRows)
{
    internal Task<Result<IReadOnlyList<AssistantAttachmentContent>>> ReadAttachmentsAsync(Guid conversationId,
        IReadOnlyList<Guid> attachmentIds, CancellationToken ct)
    {
        var owner = user.UserId ?? throw new InvalidOperationException("A session is required.");
        var access = user.Access ?? throw new InvalidOperationException("An access is required.");
        return attachments.ReadAsync(owner, access, conversationId, attachmentIds, ct);
    }

    internal static bool NeedsPreparation(string type) =>
        AssistantAuthoringSpreadsheetPolicy.SafeFileName(type) is not null || type == FileMediaTypes.WordOpenXml;

    internal async Task<Result<Guid?>> FindExampleAsync(Guid conversationId, AssistantMessageResponse message, CancellationToken ct)
    {
        var expected = message.Attachments.Where(file => StructuredAuthoringExampleMedia.Supports(file.MediaType)).ToArray();
        if (expected.Length == 0) return Result.Success<Guid?>(null);
        if (expected.Length != 1 || message.Attachments.Count != 1) return AssistantErrors.AttachmentTooMany;
        if (user.Access != Access.Business || user.UserId is not { } owner) return AssistantErrors.AttachmentNotFound;
        var row = await attachmentRows.GetAsync(owner, Access.Business, conversationId, expected[0].Id, ct);
        if (row is not { MessageId: { } bound } || bound != message.Id
            || !string.Equals(row.MediaType, expected[0].MediaType, StringComparison.Ordinal))
            return AssistantErrors.AttachmentNotFound;
        return row.Id;
    }

    internal async Task<Result<AssistantPreparedAuthoringExample?>> PrepareExampleAsync(Guid conversationId, AssistantMessageResponse message,
        bool includeTemplates, CancellationToken ct)
    {
        var source = await FindExampleAsync(conversationId, message, ct);
        if (source.IsFailure) return source.Error;
        if (source.Value is not { } attachment) return Result.Success<AssistantPreparedAuthoringExample?>(null);
        var read = await attachments.ReadAsync(user.UserId!.Value, Access.Business, conversationId, [attachment], ct);
        if (read.IsFailure) return read.Error;
        if (read.Value is not [{ } file] || file.Id != attachment || !StructuredAuthoringExampleMedia.Supports(file.MediaType))
            return AssistantErrors.AttachmentNotFound;
        await using var content = new MemoryStream(file.Bytes, writable: false);
        var prepared = await readOnly.RunAsync<IStructuredAuthoring, Result<StructuredAuthoringPreparedExample>>(
            (port, token) => port.PrepareExampleAsync(file.MediaType, content, includeTemplates, token), ct);
        if (prepared.IsFailure) return prepared.Error;
        return new AssistantPreparedAuthoringExample(file, prepared.Value);
    }

    internal async Task<Result<StructuredAuthoringSpreadsheetInput?>> ReadAsync(Guid conversationId, AssistantMessageResponse message,
        CancellationToken ct)
    {
        var spreadsheets = message.Attachments
            .Where(row => AssistantAuthoringSpreadsheetPolicy.SafeFileName(row.MediaType) is not null).ToArray();
        if (spreadsheets.Length == 0) return Result.Success<StructuredAuthoringSpreadsheetInput?>(null);
        if (spreadsheets.Length != 1 || message.Attachments.Count != 1) return AssistantErrors.AttachmentTooMany;
        return await ReadAsync(conversationId, spreadsheets[0].Id, ct);
    }

    internal async Task<Result<StructuredAuthoringSpreadsheetInput?>> ReadAsync(Guid conversationId, Guid attachmentId, CancellationToken ct)
    {
        if (user.Access != Access.Business || user.UserId is not { } owner) return AssistantErrors.AttachmentNotFound;
        var all = await attachments.ReadAsync(owner, Access.Business, conversationId, [attachmentId], ct);
        if (all.IsFailure) return all.Error;
        var file = all.Value.Single();
        if (AssistantAuthoringSpreadsheetPolicy.SafeFileName(file.MediaType) is not { } fileName)
            return AssistantErrors.AttachmentUnsupportedType;
        await using var content = new MemoryStream(file.Bytes, writable: false);
        var sample = await readOnly.RunAsync<IStructuredAuthoring, Result<StructuredAuthoringSpreadsheetSample>>(
            (authoring, token) => authoring.ReadSpreadsheetAsync(fileName, content, token), ct);
        return sample.IsSuccess ? new StructuredAuthoringSpreadsheetInput(attachmentId, sample.Value) : sample.Error;
    }
}

internal sealed record AssistantPreparedAuthoringExample(AssistantAttachmentContent File, StructuredAuthoringPreparedExample Prepared)
{
    public override string ToString() => nameof(AssistantPreparedAuthoringExample);
}
