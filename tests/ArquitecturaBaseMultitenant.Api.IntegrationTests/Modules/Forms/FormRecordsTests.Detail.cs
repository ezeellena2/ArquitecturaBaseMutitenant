using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E15 · B7 (266, 267 y precisiones 4 y 10): el detalle trae la forma de la versión de la respuesta y no la de la activa; su origen
/// dice quién la mandó y, solo con el permiso de esa bandeja, la conversación, y sin WhatsApp no hay origen; la navegación sigue a la
/// planilla con sus empates, sus filtros y sus bordes en una consulta; ausente, de otro formulario, ajena o excluida dan el mismo 404.
/// </summary>
public sealed partial class FormRecordsTests
{
    [Fact]
    public async Task The_detail_has_the_shape_of_its_version_and_an_absent_foreign_or_other_form_record_is_the_same_404()
    {
        var world = await SeedAsync("Detalle");

        // R1 es de la v1: su nombre, sus cuatro preguntas (sin litros) y ningún título, aunque la activa sea la v3.
        var (status, first) = await GetRecordAsync(world, world.Id(1));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("VIS-000001", first.GetProperty("displayNumber").GetString());
        Assert.Equal(1, first.GetProperty("versionNumber").GetInt32());
        Assert.Equal("Visita", first.GetProperty("formName").GetString());
        Assert.Equal([world.Name, world.State, world.Customer, world.Notes], FieldIds(first));
        Assert.Equal(0, first.GetProperty("titles").GetArrayLength());
        var questions = first.GetProperty("questions");
        Assert.Equal(80, questions[0].GetProperty("maxLength").GetInt32());
        Assert.Equal(["cupo", "cuit"], questions[2].GetProperty("catalogFields").EnumerateArray()
            .Select(field => field.GetProperty("key").GetString()).ToArray());
        Assert.True(IsMissing(questions[1], "catalogFields"));
        Assert.Equal("Ána", first.GetProperty("values").GetProperty(world.Name.ToString()).GetProperty("text").GetString());
        Assert.False(first.GetProperty("values").TryGetProperty(world.Liters.ToString(), out _));
        Assert.True(IsMissing(first, "sentBy") && IsMissing(first, "conversationId") && IsMissing(first, "conversationInbox"));

        // R3 es de la v3: el nombre nuevo, litros con sus decimales, fallas y el título antes de litros.
        var (_, third) = await GetRecordAsync(world, world.Id(3));
        Assert.Equal("Visita técnica", third.GetProperty("formName").GetString());
        Assert.Equal([world.Name, world.State, world.Customer, world.Notes, world.Liters, world.Urgent, world.Faults], FieldIds(third));
        Assert.Equal(2, third.GetProperty("questions")[4].GetProperty("decimals").GetInt32());
        var title = Assert.Single(third.GetProperty("titles").EnumerateArray());
        Assert.Equal(("Equipo", 4), (title.GetProperty("text").GetString(), title.GetProperty("start").GetInt32()));

        // Ausente, de otro formulario de la organización o de otra organización: el mismo 404.
        var other = await SeedAsync("Ajena");
        var otherFormId = await AddDraftFormAsync(world);
        var (absent, absentBody) = await GetRecordAsync(world, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.NotFound, absent);
        Assert.Equal(FormRecordErrors.NotFoundCode, absentBody.GetProperty("code").GetString());
        foreach (var (formWorld, recordId) in new[] { (world with { FormId = otherFormId }, world.Id(1)), (world, other.Id(1)) })
        {
            var (code, body) = await GetRecordAsync(formWorld, recordId);
            Assert.Equal(HttpStatusCode.NotFound, code);
            Assert.Equal(FormRecordErrors.NotFoundCode, body.GetProperty("code").GetString());
        }

        var reader = await FormsTestData.MemberAsync(factory, world.TenantId, Permissions.Forms.Read);
        using var forbidden = await reader.GetAsync($"{FormsTestData.Forms}/{world.FormId}/records/{world.Id(1)}", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task The_origin_shows_the_conversation_only_with_the_permission_of_its_inbox_and_nothing_without_WhatsApp()
    {
        var world = await SeedAsync("Origen");
        await WhatsAppAttentionJourney.EnableAsync(factory, world.TenantId, Ct);
        var sentAtUtc = StartUtc.AddMinutes(-30);
        var senderName = "Sofía " + Guid.NewGuid().ToString("N")[..8];
        var (customers, internalChat) = await SendFormsAsync(world, await AddAccountAsync(senderName), sentAtUtc);

        // R5 llegó por la bandeja de clientes y R4 por la interna; la dueña puede atender las dos.
        var (_, fifth) = await GetRecordAsync(world, world.Id(5));
        var (_, fourth) = await GetRecordAsync(world, world.Id(4));
        Assert.Equal(senderName, fifth.GetProperty("sentBy").GetProperty("name").GetString());
        Assert.Equal(sentAtUtc, fifth.GetProperty("sentBy").GetProperty("atUtc").GetDateTime().ToUniversalTime());
        Assert.Equal<(Guid?, string?)>((customers.ConversationId, "customers"), Conversation(fifth));
        Assert.Equal<(Guid?, string?)>((internalChat.ConversationId, "internal"), Conversation(fourth));

        // Quien atiende solo clientes ve esa conversación y no la interna; quien no atiende, ninguna, pero sí quién la mandó.
        var attendant = await FormsTestData.MemberAsync(factory, world.TenantId, Permissions.Forms.RecordsRead,
            Permissions.WhatsApp.Customers);
        var viewer = await FormsTestData.MemberAsync(factory, world.TenantId, Permissions.Forms.RecordsRead);
        Assert.Equal<(Guid?, string?)>((customers.ConversationId, "customers"),
            Conversation((await GetRecordAsync(world with { Client = attendant }, world.Id(5))).Body));
        var hidden = (await GetRecordAsync(world with { Client = attendant }, world.Id(4))).Body;
        Assert.Equal<(Guid?, string?)>((null, null), Conversation(hidden));
        Assert.Equal(senderName, hidden.GetProperty("sentBy").GetProperty("name").GetString());
        Assert.Equal<(Guid?, string?)>((null, null),
            Conversation((await GetRecordAsync(world with { Client = viewer }, world.Id(5))).Body));

        // Sin WhatsApp no hay origen.
        await WhatsAppAttentionJourney.DisableAsync(factory, world.TenantId, Ct);
        var (_, off) = await GetRecordAsync(world, world.Id(5));
        Assert.True(IsMissing(off, "sentBy"));
        Assert.Equal<(Guid?, string?)>((null, null), Conversation(off));
    }

    [Fact]
    public async Task Navigation_follows_the_sheet_with_its_ties_filters_and_borders_in_one_query()
    {
        var world = await SeedAsync("Navegación");
        // R3 llega a la misma hora que R2: con el mismo estado y la misma hora, desempata el Id.
        await MoveAsync(world, 3, StartUtc.AddHours(1));

        (string? Sort, Guid? Field, Guid? CatalogField)[] sorts =
        [
            (null, null, null), ("submittedAtUtc", null, null), ("number", null, null), ("-number", null, null),
            ("field", world.State, null), ("-field", world.State, null), ("catalogField", world.Customer, world.Quota),
            ("-catalogField", world.Customer, world.Quota), ("field", world.Liters, null), ("-field", world.Liters, null),
            ("-field", world.Urgent, null), ("field", world.Name, null), ("respondentKind", null, null), ("-channel", null, null),
        ];
        foreach (var (sort, field, catalogField) in sorts)
            await AssertNavigationFollowsTheSheetAsync(world, new { sort, sortFieldId = field, sortCatalogFieldId = catalogField });
        await AssertNavigationFollowsTheSheetAsync(world,
            new { sort = "-field", sortFieldId = world.State, filters = new { versions = new[] { 3 } } });
        await AssertNavigationFollowsTheSheetAsync(world, new { filters = new { search = "ruido" } });

        // Con «Abierto», R2 y R3 empatan en el estado y en la hora: van por su Id, en el orden de PostgreSQL (el de sus bytes).
        var open = new { sort = "field", sortFieldId = world.State, filters = Open(world) };
        await AssertNavigationFollowsTheSheetAsync(world, open);
        var (_, tied) = await SearchAsync(world, open);
        Assert.Equal([.. new[] { world.Id(2), world.Id(3) }.OrderBy(id => id.ToString("D"), StringComparer.Ordinal)],
            tied.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).ToArray());

        // Una respuesta que los filtros dejan afuera es el mismo 404 que una que no existe.
        var (excluded, excludedBody) = await PostAsync(world, $"{world.Id(1)}/navigation", open);
        Assert.Equal(HttpStatusCode.NotFound, excluded);
        Assert.Equal(FormRecordErrors.NotFoundCode, excludedBody.GetProperty("code").GetString());
        var (absent, _) = await PostAsync(world, $"{Guid.NewGuid()}/navigation", new { });
        Assert.Equal(HttpStatusCode.NotFound, absent);
        var (unsorted, _) = await PostAsync(world, $"{world.Id(1)}/navigation", new { sort = "field", sortFieldId = world.Faults });
        Assert.Equal(HttpStatusCode.BadRequest, unsorted);

        // Una sola consulta, sin funciones de ventana, también ordenando por un dato sellado.
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(world.TenantId);
        var query = new FormRecordQuery(world.FormId, new HashSet<Guid>([world.VersionIds[1], world.VersionIds[3]]), null, null,
            new HashSet<Guid>(), false, new HashSet<Guid>(), new HashSet<Guid>(), null, null, [],
            new FormRecordSort(FormRecordSortKey.CatalogField, true, world.Customer, world.Quota, FormRecordSortValueType.Number));
        var sql = FormRecordQueryFilters.Navigate(services.GetRequiredService<ApplicationDbContext>(), world.TenantId, query, world.Id(1))
            .ToQueryString();
        Assert.DoesNotContain(" OVER ", sql, StringComparison.OrdinalIgnoreCase);
    }

    // Recorre la planilla entera con ese pedido y comprueba, en cada respuesta, su anterior, su siguiente, su posición y el total.
    private static async Task AssertNavigationFollowsTheSheetAsync(World world, object request)
    {
        var body = JsonSerializer.SerializeToElement(request, JsonSerializerOptions.Web);
        var search = JsonSerializer.Deserialize<Dictionary<string, object?>>(body)!;
        search["pageSize"] = 50;
        var (status, page) = await SearchAsync(world, search);
        Assert.Equal(HttpStatusCode.OK, status);
        Guid[] ids = [.. page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid())];
        Assert.NotEmpty(ids);
        for (var index = 0; index < ids.Length; index++)
        {
            var (found, navigation) = await PostAsync(world, $"{ids[index]}/navigation", body);
            Assert.Equal(HttpStatusCode.OK, found);
            Assert.Equal<(Guid?, Guid?, int, int)>(
                (index == 0 ? null : ids[index - 1], index == ids.Length - 1 ? null : ids[index + 1], index + 1, ids.Length),
                (OptionalId(navigation, "previousId"), OptionalId(navigation, "nextId"), navigation.GetProperty("position").GetInt32(),
                    navigation.GetProperty("total").GetInt32()));
        }
    }

    private static object Open(World world) => new
    {
        conditions = new[] { new { fieldId = world.State, @operator = "in", values = new[] { world.Open.ToString() } } },
    };

    private static async Task<(HttpStatusCode Status, JsonElement Body)> GetRecordAsync(World world, Guid recordId)
    {
        using var response = await world.Client.GetAsync($"{FormsTestData.Forms}/{world.FormId}/records/{recordId}", Ct);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return (response.StatusCode, document.RootElement.Clone());
    }

    private static Guid[] FieldIds(JsonElement detail) =>
        [.. detail.GetProperty("questions").EnumerateArray().Select(question => question.GetProperty("fieldId").GetGuid())];

    private static bool IsMissing(JsonElement element, string name) =>
        !element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null;

    private static Guid? OptionalId(JsonElement element, string name) => IsMissing(element, name) ? null : element.GetProperty(name).GetGuid();

    private static (Guid? Id, string? Inbox) Conversation(JsonElement detail) => (OptionalId(detail, "conversationId"),
        IsMissing(detail, "conversationInbox") ? null : detail.GetProperty("conversationInbox").GetString());

    // Cambia la hora de recepción de una respuesta, para empatar dos en todo menos el Id.
    private async Task MoveAsync(World world, int number, DateTime submittedAtUtc)
    {
        var recordId = world.Id(number);
        await WriteAsync(world, (services, ct) => services.GetRequiredService<ApplicationDbContext>().Database.ExecuteSqlInterpolatedAsync(
            $"""UPDATE tenant."FormRecords" SET "SubmittedAtUtc" = {submittedAtUtc} WHERE "Id" = {recordId}""", ct));
    }

    // Un formulario en borrador de la misma organización, sin versiones ni respuestas.
    private async Task<Guid> AddDraftFormAsync(World world)
    {
        var definition = FormDefinition.Create("Otro", "OTR", FormAudience.Both, "Enviar",
            [Input(FormQuestionType.ShortText, "Nombre", maxLength: 80)], []).Value;
        await WriteAsync(world, (services, _) =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.Add(definition);
            db.Add(FormDefinitionState.Create(definition.Id));
            return Task.CompletedTask;
        });
        return definition.Id;
    }

    // Una cuenta con ese nombre, que manda los formularios.
    private async Task<Guid> AddAccountAsync(string displayName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var userId = Guid.Empty;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            userId = (await services.GetRequiredService<IUserRepository>().CreateAsync(displayName, "es-AR",
                "America/Argentina/Buenos_Aires", ct)).Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return userId;
    }

    /// <summary>
    /// Un número conectado con un chat de cliente y uno interno (el de la dueña), y desde cada uno un formulario que mandó
    /// <paramref name="senderId"/>: R5 llega por el de clientes y R4 por el interno, con la clave <c>whatsapp:&lt;sesión&gt;</c> que
    /// deja la captura.
    /// </summary>
    private async Task<(FormRecordOriginChat Customers, FormRecordOriginChat Internal)> SendFormsAsync(World world, Guid senderId,
        DateTime sentAtUtc)
    {
        var channel = WhatsAppChannel.Connect(world.TenantId, null, WhatsAppAttentionJourney.NewNumberId(),
            "waba" + Guid.NewGuid().ToString("N")[..12], PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, "Origen", false,
            false, WhatsAppChannelSource.Signup, "America/Argentina/Buenos_Aires", sentAtUtc);
        var customerPhone = PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value;
        var customer = WhatsAppCustomer.Create(customerPhone, sentAtUtc);
        var customerChat = WhatsAppChat.ForCustomer(channel.Id, customerPhone, customer.Id, sentAtUtc);
        var memberChat = WhatsAppChat.ForMember(channel.Id, PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, world.OwnerId,
            sentAtUtc);
        var binding = WhatsAppFlowBinding.Create(Guid.NewGuid(), world.VersionIds[3], channel.WabaId, "Visita técnica · v3 · ab63a1f9",
            WhatsAppFlowLimits.Profile, Hex64(), "[]", sentAtUtc);
        var toCustomer = WhatsAppFlowSession.CreateForCustomer(customerChat.Id, customer.Id, senderId, binding.VersionId, 3, binding.Id,
            "Visita técnica", "es-AR", Hex64(), sentAtUtc, sentAtUtc.AddHours(24), protectedOffer: null, offerHash: null);
        var toMember = WhatsAppFlowSession.CreateForMember(memberChat.Id, world.OwnerId, senderId, binding.VersionId, 3, binding.Id,
            "Visita técnica", "es-AR", Hex64(), sentAtUtc, sentAtUtc.AddHours(24), protectedOffer: null, offerHash: null);
        await WriteAsync(world, async (services, ct) =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.Add(channel);
            db.AddRange(customer, customerChat, memberChat, binding, toCustomer, toMember);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty,
                world.TenantId, "Origen de respuestas", sentAtUtc));
            foreach (var (recordId, sourceKey) in new[] { (world.Id(5), $"whatsapp:{toCustomer.Id:D}"), (world.Id(4), $"whatsapp:{toMember.Id:D}") })
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"""UPDATE tenant."FormRecords" SET "SourceKey" = {sourceKey} WHERE "Id" = {recordId}""", ct);
        });
        return (new(customerChat.Id), new(memberChat.Id));
    }

    // Escribe en la organización de la prueba, dentro de una transacción.
    private async Task WriteAsync(World world, Func<IServiceProvider, CancellationToken, Task> write)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(world.TenantId);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await write(services, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    private static string Hex64() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    private sealed record FormRecordOriginChat(Guid ConversationId);
}
