using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Auditing;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Auditing;

/// <summary>
/// La lectura de la auditoría de la organización (ADR 0074), con el mismo <see cref="IOrganizationAuditService"/> de su
/// pantalla. Expone los filtros de categoría, actor y búsqueda, y proyecta qué registro cambió anotando actores y personas
/// afectadas sin teléfonos ni identificaciones fiscales. A quien ya se dio de baja no lo nombra ni lo anota: la charla quedaría atada a
/// alguien que no está, y el turno se cortaría.
/// </summary>
internal sealed class OrganizationAuditReadSource(IOrganizationAuditService audit) : IReadCapabilitySource
{
    internal const string Audit = "org_audit";

    public ResourceManager Texts => CapabilityTexts.ResourceManager;

    public IReadOnlyList<ReadCapability> Capabilities { get; } =
    [
        new(Audit, 1, Access.Business, [Permissions.Audit.Read], null,
            [
                new("cursor", "string"),
                new("fromUtc", "utc"),
                new("toUtc", "utc"),
                new("category", "string", Values: [.. OrganizationAuditCategories.EntityTypes.Keys]),
                new("actorId", "uuid"),
                new("actorKind", "string", Values: Enum.GetNames<AuditActorKind>()),
                new("search", "string"),
                new("channel", "string", Values: Enum.GetNames<AuditChannel>()),
            ])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = ["GET api/organization/audit"],
            Screen = "business.audit",
        },
    ];

    public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(arguments);
        if (capability.Key != Audit) throw new ArgumentOutOfRangeException(nameof(capability), capability.Key, "Not an Audit capability.");
        var result = await audit.ListAsync(new ListOrganizationAuditRequest
        {
            After = arguments.Text("cursor"),
            Limit = CapabilityLimits.PageRows,
            Period = "all",
            FromUtc = arguments.Instant("fromUtc"),
            ToUtc = arguments.Instant("toUtc"),
            Category = arguments.Text("category"),
            ActorId = arguments.Id("actorId"),
            ActorKind = arguments.Text("actorKind"),
            Search = arguments.Text("search"),
            Channel = arguments.Text("channel"),
        }, cancellationToken);
        if (result.IsFailure) return result.Error;
        var page = result.Value;
        var rows = page.Items.Take(CapabilityLimits.PageRows).ToArray();
        var hiddenFields = HiddenFieldLabels();
        var items = rows.Select(row => ProjectRow(row, hiddenFields)).ToArray();
        var subjects = rows.SelectMany(row => SubjectsOf(row, hiddenFields)).ToArray();
        return CapabilityValue.Of(page, new CapabilityAssistantProjection(
            new { Items = items, page.NextCursor, page.HasMore, Partial = false }, subjects));
    }

    private static object ProjectRow(OrganizationAuditEntryResponse row, HashSet<string> hiddenFields)
    {
        var affected = VisibleName(row);
        // El texto de la fila nombra a la persona: si ese nombre no puede ir, se vuelve a armar con el que sí, o sin ninguno.
        var actionText = string.Equals(affected, row.AffectedDisplayName, StringComparison.Ordinal)
            ? row.ActionText
            : AuditTexts.Summary(Enum.Parse<AuditAction>(row.Action), row.EntityType, affected, null, []);
        var hideEmail = HidesAffected(row);
        var changes = row.Changes
            .Where(change => !hiddenFields.Contains(change.Field) && !(hideEmail && IsEmailField(change.Field)))
            .Select(change => new { change.Field, change.OldValue, change.NewValue })
            .ToArray();
        // Va lo que se lee en la pantalla. Los códigos internos y el identificador de la fila, que ninguna otra lectura pide, no: ocupaban la
        // quinta parte.
        return new
        {
            row.OccurredAtUtc,
            ActionText = actionText,
            row.EntityText,
            AffectedDisplayName = affected,
            row.WhereText,
            // Quién fue, como en la pantalla: su nombre o, si no fue una persona, «Sistema», «Plataforma» o la integración.
            ActorDisplayName = row.ActorDeletionStarted ? FormattingTexts.DeletedAccount : row.ActorDisplayName ?? row.ActorText,
            row.ChannelText,
            Changes = changes,
        };
    }

    private static IEnumerable<CapabilitySubject> SubjectsOf(OrganizationAuditEntryResponse row, HashSet<string> hiddenFields)
    {
        if (row.ActorKind == nameof(AuditActorKind.User) && row.ActorId is { } actorId && !row.ActorDeletionStarted)
            yield return CapabilitySubject.Account(actorId, row.ActorDisplayName, row.ActorEmail?.DisplayValue);

        if (HidesAffected(row)) yield break;

        var emailChange = row.EntityType == nameof(Invitation)
            ? row.Changes.FirstOrDefault(change => !hiddenFields.Contains(change.Field) && IsEmailField(change.Field))?.NewValue
            : null;
        if (row.AffectedUserId is { } affectedUserId)
            yield return CapabilitySubject.Account(affectedUserId, row.AffectedDisplayName, emailChange);
        if (row.AffectedMemberId is { } affectedMemberId
            && (row.AffectedUserId is null || row.EntityType == nameof(Invitation)))
            yield return CapabilitySubject.Member(affectedMemberId, row.AffectedDisplayName, emailChange);
    }

    // De una cuenta borrada se dice lo mismo que en la pantalla; quien nunca tuvo cuenta acá queda sin nombre.
    private static string? VisibleName(OrganizationAuditEntryResponse row) =>
        !HidesAffected(row) ? row.AffectedDisplayName
        : row.AffectedDeletionStarted && row.AffectedUserId is not null ? FormattingTexts.DeletedAccount : null;

    private static bool HidesAffected(OrganizationAuditEntryResponse row) => row.AffectedDeletionStarted || NamesAPhone(row);

    private static bool NamesAPhone(OrganizationAuditEntryResponse row) =>
        PersonalDataMask.IsMaskedPhone(row.AffectedDisplayName) || PhoneNamePolicy.IsPhone(row.AffectedDisplayName);

    private static bool IsEmailField(string field) =>
        string.Equals(field, AuditTexts.Field("Email"), StringComparison.OrdinalIgnoreCase);

    private static HashSet<string> HiddenFieldLabels() => new(StringComparer.OrdinalIgnoreCase)
    {
        AuditTexts.Field("Phone"),
        AuditTexts.Field("ContactPhone"),
        AuditTexts.Field("TaxId"),
        AuditTexts.Field("TaxNumber"),
    };
}
