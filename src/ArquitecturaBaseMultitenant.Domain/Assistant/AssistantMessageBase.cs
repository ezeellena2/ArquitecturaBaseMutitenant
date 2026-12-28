using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

/// <summary>Base de los mensajes de una conversación del Asistente, con su contexto de pantalla o fuentes y sujetos citados.</summary>
public abstract class AssistantMessageBase : Entity, IVersioned
{
    public const int MaxContextJsonBytes = 2048;
    private const int MaxStoredSubjectLabels = 256;
    private const int MaxStoredLabelLength = 200;
    public uint Version { get; private set; }
    public Guid ConversationId { get; private set; }
    public string Role { get; private set; } = string.Empty;
    public AssistantPersistedMessageStatus Status { get; private set; }
    public string? Text { get; private set; }
    public bool? PositiveFeedback { get; private set; }
    public string? ToolKey { get; private set; }
    public long? ToolDurationMilliseconds { get; private set; }
    public AssistantPersistedToolState? ToolState { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public string? LinksJson { get; private set; }
    public string? ContextJson { get; private set; }
    public Guid[] SubjectUserIds { get; private set; } = [];
    public Guid[]? SubjectMemberIds { get; private set; }
    public string? SubjectLabelsJson { get; private set; }
    public bool PrivacySubjectsKnown { get; private set; }
    public void SetContext(string contextJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contextJson);
        if (Encoding.UTF8.GetByteCount(contextJson) > MaxContextJsonBytes)
            throw new ArgumentException("Message context exceeds the 2 KiB limit.", nameof(contextJson));
        ContextJson = contextJson;
    }
    public void SetPrivacySubjects(IReadOnlyCollection<Guid> subjects)
    {
        SubjectUserIds = subjects.Where(id => id != Guid.Empty).Distinct().Order().ToArray();
        PrivacySubjectsKnown = true;
    }
    public void AddPrivacySubjects(IReadOnlyCollection<Guid> subjects)
    {
        if (!PrivacySubjectsKnown) throw new InvalidOperationException("Unknown message provenance cannot be upgraded by a later tool.");
        SetPrivacySubjects(SubjectUserIds.Concat(subjects).ToArray());
    }
    public void SetSubjectMembers(IReadOnlyCollection<Guid> memberIds)
    {
        var normalized = memberIds.Where(id => id != Guid.Empty).Distinct().Order().ToArray();
        SubjectMemberIds = normalized.Length == 0 ? null : normalized;
    }
    public void AddSubjectMembers(IReadOnlyCollection<Guid> memberIds)
    {
        if (memberIds.Count == 0) return;
        SetSubjectMembers((SubjectMemberIds ?? []).Concat(memberIds).ToArray());
    }
    public void AddSubjectLabels(IReadOnlyCollection<AssistantSubjectLabel> labels)
    {
        if (labels.Count == 0) return;
        var map = ParseSubjectLabelsMutable(SubjectLabelsJson);
        var count = map.Values.Sum(set => set.Count);
        foreach (var entry in labels)
        {
            if (entry.UserId == Guid.Empty || string.IsNullOrWhiteSpace(entry.Label)) continue;
            var trimmed = entry.Label.Trim();
            if (trimmed.Length > MaxStoredLabelLength) trimmed = trimmed[..MaxStoredLabelLength];
            if (!map.TryGetValue(entry.UserId, out var set))
            {
                set = new HashSet<string>(StringComparer.Ordinal);
                map[entry.UserId] = set;
            }
            if (count >= MaxStoredSubjectLabels && !set.Contains(trimmed)) continue;
            if (set.Add(trimmed)) count++;
        }
        SubjectLabelsJson = map.Count == 0 ? null : JsonSerializer.Serialize(
            map.OrderBy(pair => pair.Key).ToDictionary(pair => pair.Key, pair => pair.Value.Order(StringComparer.Ordinal).ToArray()));
    }
    public static IReadOnlyDictionary<Guid, IReadOnlyList<string>> ParseSubjectLabels(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new Dictionary<Guid, IReadOnlyList<string>>();
        var map = ParseSubjectLabelsMutable(json);
        return map.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)pair.Value.ToArray());
    }
    private static Dictionary<Guid, HashSet<string>> ParseSubjectLabelsMutable(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            var raw = JsonSerializer.Deserialize<Dictionary<Guid, string[]>>(json);
            if (raw is null) return [];
            var map = new Dictionary<Guid, HashSet<string>>();
            foreach (var (key, values) in raw)
            {
                if (key == Guid.Empty || values is null) continue;
                var valid = values.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).ToHashSet(StringComparer.Ordinal);
                if (valid.Count > 0) map[key] = valid;
            }
            return map;
        }
        catch (JsonException) { return []; }
    }

    public void SetLinks(string linksJson) { ArgumentException.ThrowIfNullOrWhiteSpace(linksJson); LinksJson = linksJson; }
    public void Checkpoint(string text) { Text = text; }
    public void Finish(string status)
    {
        var state = Enum.Parse<AssistantPersistedMessageStatus>(status);
        if (!Enum.IsDefined(state)) throw new ArgumentException("A defined status is required.", nameof(status));
        Status = state;
    }
    public void SetFeedback(bool? positive)
    {
        PositiveFeedback = positive;
    }

    protected void Initialize(Guid conversationId, string role, string status, string? text, DateTime nowUtc)
    {
        if (conversationId == Guid.Empty) throw new ArgumentException("A conversation is required.", nameof(conversationId));
        ArgumentException.ThrowIfNullOrWhiteSpace(role);
        ArgumentException.ThrowIfNullOrWhiteSpace(status);
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC is required.", nameof(nowUtc));
        ConversationId = conversationId; Role = role; Finish(status); Text = text; CreatedAtUtc = nowUtc;
    }
}
