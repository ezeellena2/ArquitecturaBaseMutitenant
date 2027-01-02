using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Auditing;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Auditing;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Auditing;

/// <summary>
/// Qué le llega a la IA de la auditoría según a quién nombra la fila: un nombre o un correo se conservan y anotan a la persona; un
/// teléfono, enmascarado o entero, sale sin nombre, sin el cambio de correo y con el texto de la fila sin persona. A quien se dio de baja no
/// se lo nombra ni se lo anota, porque el turno se cortaría.
/// </summary>
public sealed class OrganizationAuditReadSourceTests
{
    private const string Where = "Toda la organización";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_person_who_accepted_an_email_invitation_keeps_the_name_and_is_noted()
    {
        var userId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var row = Row("Invitation", "Updated", "Ana Gómez", "Ana Gómez aceptó la invitación") with
        {
            AffectedUserId = userId,
            AffectedMemberId = memberId,
        };

        var (item, projection) = await ReadAsync(row);

        Assert.Equal("Ana Gómez", item.GetProperty("affectedDisplayName").GetString());
        Assert.Equal("Ana Gómez aceptó la invitación", item.GetProperty("actionText").GetString());
        Assert.Single(item.GetProperty("changes").EnumerateArray());
        Assert.Contains(userId, projection.SubjectUserIds);
        Assert.Contains(memberId, projection.SubjectMemberIds);
    }

    [Theory]
    [InlineData("Invitation", "Created", "•••• 4521")]
    [InlineData("Invitation", "Updated", "•••• 4521")]
    [InlineData("Invitation", "Deleted", "••••")]
    [InlineData("Member", "Updated", "•••• 4521")]
    [InlineData("RoleAssignment", "Created", "+5491134567812")]
    public async Task A_row_that_names_a_phone_reaches_the_model_without_it(string entityType, string action, string name)
    {
        var row = Row(entityType, action, name, $"Cambió los roles de {name}") with
        {
            AffectedUserId = Guid.NewGuid(),
            AffectedMemberId = Guid.NewGuid(),
        };

        var (item, projection) = await ReadAsync(row);

        Assert.Equal(JsonValueKind.Null, item.GetProperty("affectedDisplayName").ValueKind);
        Assert.Equal(AuditTexts.Summary(Enum.Parse<AuditAction>(action), entityType, null, null, []),
            item.GetProperty("actionText").GetString());
        Assert.Empty(item.GetProperty("changes").EnumerateArray());
        Assert.Empty(projection.Subjects);
    }

    /// <summary>La invitación que cerró una baja: la pantalla la sigue nombrando con el correo a medias.</summary>
    [Fact]
    public async Task Someone_invited_who_deleted_the_account_reaches_the_model_without_a_name_and_is_not_noted()
    {
        var row = Row("Invitation", "Created", "an•••@example.test", "Invitó a an•••@example.test") with
        {
            AffectedMemberId = Guid.NewGuid(),
            AffectedDeletionStarted = true,
        };

        var (item, projection) = await ReadAsync(row);

        Assert.DoesNotContain("example.test", item.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Null, item.GetProperty("affectedDisplayName").ValueKind);
        Assert.Empty(projection.Subjects);
    }

    /// <summary>Con la baja terminada la pantalla ya dice «Cuenta borrada» y el texto de la fila queda igual; mientras corre, todavía trae el nombre.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_deleted_account_is_named_as_deleted_and_is_not_noted(bool finished)
    {
        var name = finished ? FormattingTexts.DeletedAccount : "Bruno Díaz";
        var row = Row("Member", "Updated", name, $"Quitó a {name}") with
        {
            ActorKind = nameof(AuditActorKind.User),
            ActorId = Guid.NewGuid(),
            ActorDisplayName = name,
            ActorDeletionStarted = true,
            AffectedUserId = Guid.NewGuid(),
            AffectedMemberId = Guid.NewGuid(),
            AffectedDeletionStarted = true,
        };

        var (item, projection) = await ReadAsync(row);

        Assert.Equal(FormattingTexts.DeletedAccount, item.GetProperty("affectedDisplayName").GetString());
        Assert.Equal(FormattingTexts.DeletedAccount, item.GetProperty("actorDisplayName").GetString());
        Assert.Contains(FormattingTexts.DeletedAccount, item.GetProperty("actionText").GetString(), StringComparison.Ordinal);
        if (finished) Assert.Equal(row.ActionText, item.GetProperty("actionText").GetString());
        Assert.DoesNotContain("Bruno", item.GetRawText(), StringComparison.Ordinal);
        Assert.Empty(projection.Subjects);
    }

    /// <summary>
    /// Quién fue se lee en un solo dato, como en la pantalla: el nombre de la persona o, sin una, «Sistema», «Plataforma» o la integración.
    /// Lo interno no va: ocupaba la quinta parte de lo que lee la IA.
    /// </summary>
    [Theory]
    [InlineData(nameof(AuditActorKind.User), "Persona", "Lucía Fernández", "Lucía Fernández")]
    [InlineData(nameof(AuditActorKind.User), "Persona", null, "Persona")]
    [InlineData(nameof(AuditActorKind.System), "Sistema", null, "Sistema")]
    [InlineData(nameof(AuditActorKind.PlatformOperator), "Plataforma", null, "Plataforma")]
    [InlineData(nameof(AuditActorKind.Integration), "Integración ERP", null, "Integración ERP")]
    public async Task A_row_says_who_did_it_in_one_field_and_carries_nothing_internal(string kind, string text, string? name, string expected)
    {
        var row = Row("Invitation", "Created", "an•••@example.test", "Invitó a an•••@example.test") with
        {
            ActorKind = kind,
            ActorText = text,
            ActorDisplayName = name,
        };

        var (item, _) = await ReadAsync(row);

        Assert.Equal(expected, item.GetProperty("actorDisplayName").GetString());
        Assert.Equal(["occurredAtUtc", "actionText", "entityText", "affectedDisplayName", "whereText", "actorDisplayName", "channelText", "changes"],
            item.EnumerateObject().Select(field => field.Name));
    }

    private static OrganizationAuditEntryResponse Row(string entityType, string action, string affected, string actionText) =>
        new(Guid.NewGuid(), new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc), action, actionText, entityType, "Invitación",
            affected, Where, nameof(AuditActorKind.System), "Sistema", null, null,
            [new OrganizationAuditChangeResponse(AuditTexts.Field("Email"), null, "an•••@example.test")], null);

    private static async Task<(JsonElement Item, CapabilityAssistantProjection Projection)> ReadAsync(OrganizationAuditEntryResponse row)
    {
        var source = new OrganizationAuditReadSource(new Audit(row));
        var result = await source.ExecuteAsync(source.Capabilities.Single(),
            new CapabilityArguments(JsonSerializer.SerializeToElement(new { })), Ct);
        var projection = result.Value.AssistantProjection!;
        var data = JsonSerializer.SerializeToElement(projection.Data, JsonSerializerOptions.Web);
        return (data.GetProperty("items").EnumerateArray().Single(), projection);
    }

    private sealed class Audit(OrganizationAuditEntryResponse row) : IOrganizationAuditService
    {
        public Task<Result<CursorResult<OrganizationAuditEntryResponse>>> ListAsync(ListOrganizationAuditRequest request,
            CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success(new CursorResult<OrganizationAuditEntryResponse>([row], null, false)));

        public Task<Result<IReadOnlyList<OrganizationAuditActorResponse>>> ListActorsAsync(ListOrganizationAuditRequest request,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Result<PagedResult<OrganizationAuditActorResponse>>> ListActorsPagedAsync(ListOrganizationAuditActorsRequest request,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
