namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormRuleNoticeReader
{
    Task<IReadOnlyList<FormFailedRuleNoticeRow>> ListFailedAsync(int limit, CancellationToken ct);
}

public sealed record FormFailedRuleNoticeRow(Guid RecipientId, uint Version, Guid DefinitionId, Guid RecordId,
    string Prefix, int Number, DateTime OccurredAtUtc);
