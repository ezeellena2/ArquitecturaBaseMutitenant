using System.Net.Http.Json;
using System.Security.Claims;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>Lo que arman las pruebas de las rutas de Formularios: el módulo prendido y una organización con su dueño.</summary>
internal static class FormsTestData
{
    internal const string Forms = "/api/organization/forms";
    internal const string Catalogs = "/api/organization/forms/catalogs";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal static HttpClient Client(ApiFactory factory) =>
        factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    /// <summary>Prende <c>forms</c> en la organización, como lo deja Plataforma, con su evento de seguridad.</summary>
    internal static async Task EnableAsync(WebApplicationFactory<Program> factory, Guid tenantId, string feature = "forms")
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(
                TenantFeature.Create(tenantId, feature, true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System,
                Guid.Empty, tenantId, "Forms fixture grant", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    /// <summary>Una organización nueva con <c>forms</c> prendido y el cliente de su dueño, que entra como empresa.</summary>
    internal static Task<(HttpClient Client, Guid TenantId, Guid OwnerId)> BusinessAsync(ApiFactory factory, string name) =>
        BusinessAsync(factory, factory, name);

    /// <summary>
    /// Lo mismo con la cuenta en un host propio (por ejemplo, con <see cref="KestrelRequestFeatures"/>): el cliente entra por ese
    /// host y los datos van a la base de <paramref name="factory"/>, la misma.
    /// </summary>
    internal static async Task<(HttpClient Client, Guid TenantId, Guid OwnerId)> BusinessAsync(ApiFactory factory,
        WebApplicationFactory<Program> host, string name)
    {
        var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, name + " " + Guid.NewGuid().ToString("N")[..8], Ct);
        await EnableAsync(factory, tenantId);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        return (client, tenantId, owner.UserId);
    }

    /// <summary>Un catálogo a mano con sus opciones, guardado por el servicio con la organización en el alcance.</summary>
    internal static Task<FormCatalogResponse> CreateManualAsync(ApiFactory factory, Guid tenantId, string name,
        params (string Code, string Text)[] items) => CreateManualAsync(factory, tenantId, name, [], items);

    /// <summary>Lo mismo con sus campos (E13), que nacen sin valores.</summary>
    internal static async Task<FormCatalogResponse> CreateManualAsync(ApiFactory factory, Guid tenantId, string name,
        IReadOnlyList<FormCatalogFieldInput> fields, IReadOnlyList<(string Code, string Text)> items)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var created = await services.GetRequiredService<IFormCatalogService>().CreateAsync(new CreateFormCatalogRequest(name, null,
            FormCatalogSource.Manual, null,
            [.. items.Select((item, index) => new FormCatalogItemInput(null, $"n{index}", item.Code, item.Text, null, null, true))],
            null, null, null, fields), Ct);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Code : null);
        return created.Value.Catalog;
    }

    /// <summary>Un miembro de la organización que entra como empresa, sin roles o con un rol que da solo ese permiso.</summary>
    internal static Task<HttpClient> MemberAsync(ApiFactory factory, Guid tenantId, string? permission) =>
        MemberAsync(factory, tenantId, permission is null ? [] : [permission]);

    /// <summary>Un miembro de la organización que entra como empresa, sin roles o con un rol que da exactamente esos permisos.</summary>
    internal static Task<HttpClient> MemberAsync(ApiFactory factory, Guid tenantId, params string[] permissions) =>
        MemberAsync(factory, factory, tenantId, permissions);

    internal static async Task<HttpClient> MemberAsync(ApiFactory factory, WebApplicationFactory<Program> host, Guid tenantId,
        params string[] permissions)
    {
        var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        await GrantAsync(factory, tenantId, memberId, permissions);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        return client;
    }

    /// <summary>Le da al miembro un rol nuevo con exactamente esos permisos; sin ninguno, no hace nada.</summary>
    internal static async Task GrantAsync(ApiFactory factory, Guid tenantId, Guid memberId, params string[] permissions)
    {
        if (permissions.Length == 0) return;
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var role = Role.Create("Rol " + Guid.NewGuid().ToString("N")[..8], null, RoleScope.Organization, null, permissions).Value;
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.Add(role);
            db.Add(RoleAssignment.Assign(memberId, role.Id, role.Scope, null, null).Value);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    /// <summary>
    /// Un formulario publicado (v1, con una pregunta de texto corto) con <paramref name="records"/> respuestas de esa cuenta, guardadas
    /// como las deja la captura (E14): numeradas desde 1, un minuto entre cada una desde <paramref name="startUtc"/> y con
    /// <paramref name="text"/> como valor, si lo lleva. Lo usan las pruebas de rutas y de volumen de las respuestas (E15).
    /// </summary>
    internal static async Task<(Guid FormId, Guid FieldId, Guid[] RecordIds)> SeedPublishedFormAsync(ApiFactory factory, Guid tenantId,
        Guid respondentUserId, string name, string prefix, int records, DateTime startUtc, string? text = null, Guid? optionCatalogId = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var recordIds = new Guid[records];
        Guid formId = Guid.Empty, fieldId = Guid.Empty;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var questions = new List<FormDraftQuestionInput>
            {
                new(null, FormQuestionType.ShortText, "Nombre", Help: null, Required: false, 80, null, null, null,
                    CatalogId: null, Presentation: null, []),
            };
            if (optionCatalogId is not null)
                questions.Add(new(null, FormQuestionType.Choice, "Opción", null, false, null, null, null, null, optionCatalogId, null, []));
            var definition = FormDefinition.Create(name, prefix, FormAudience.Both, "Enviar", questions, []).Value;
            var state = FormDefinitionState.Create(definition.Id);
            state.LockPrefix(startUtc);
            var version = FormVersion.Seal(definition, 1, respondentUserId, startUtc.AddHours(-1)).Value;
            var publication = FormPublication.Create(definition.Id, version.Id, respondentUserId, startUtc.AddHours(-1));
            Assert.True(publication.BeginPreparing().IsSuccess);
            Assert.True(publication.PublishAndActivate(state, startUtc.AddHours(-1)).IsSuccess);
            db.AddRange(definition, state, version, publication);
            (formId, fieldId) = (definition.Id, FormDraft.QuestionsFromJson(version.QuestionsJson)[0].FieldId);
            for (var index = 0; index < records; index++)
            {
                var submittedAtUtc = startUtc.AddMinutes(index);
                var record = FormRecord.CreateMember(definition.Id, version.Id, state.IssueNextNumber(), $"whatsapp:{Guid.CreateVersion7():D}",
                    "whatsapp", respondentUserId, [], submittedAtUtc, submittedAtUtc);
                db.Add(record);
                if (text is not null) db.Add(FormRecordValue.ForText(record.Id, fieldId, FormQuestionType.ShortText, text));
                recordIds[index] = record.Id;
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return (formId, fieldId, recordIds);
    }

    /// <summary>
    /// Publica el borrador de un formulario como su versión siguiente, activa, como lo deja «Publicar» cuando el canal confirma, y le
    /// carga <paramref name="records"/> respuestas de esa cuenta, numeradas desde la que sigue y un minuto entre cada una, con los
    /// valores que arma <paramref name="values"/> para cada respuesta y las preguntas de la versión (E17: una copia publicada con las
    /// mismas identidades que su original).
    /// </summary>
    internal static async Task<Guid[]> PublishWithRecordsAsync(ApiFactory factory, Guid tenantId, Guid formId, Guid respondentUserId,
        int records, DateTime startUtc, Func<Guid, IReadOnlyList<FormDraftQuestion>, IEnumerable<FormRecordValue>> values)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var recordIds = new Guid[records];
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var definition = await db.Set<FormDefinition>().AsNoTracking().SingleAsync(row => row.Id == formId, ct);
            var state = await db.Set<FormDefinitionState>().SingleAsync(row => row.DefinitionId == formId, ct);
            var number = (await db.Set<FormVersion>().Where(row => row.DefinitionId == formId).MaxAsync(row => (int?)row.Number, ct) ?? 0) + 1;
            state.LockPrefix(startUtc);
            var version = FormVersion.Seal(definition, number, respondentUserId, startUtc.AddHours(-1)).Value;
            var publication = FormPublication.Create(formId, version.Id, respondentUserId, startUtc.AddHours(-1));
            Assert.True(publication.BeginPreparing().IsSuccess);
            Assert.True(publication.PublishAndActivate(state, startUtc.AddHours(-1)).IsSuccess);
            db.AddRange(version, publication);
            var questions = FormDraft.QuestionsFromJson(version.QuestionsJson);
            for (var index = 0; index < records; index++)
            {
                var submittedAtUtc = startUtc.AddMinutes(index);
                var record = FormRecord.CreateMember(formId, version.Id, state.IssueNextNumber(), $"whatsapp:{Guid.CreateVersion7():D}",
                    "whatsapp", respondentUserId, [], submittedAtUtc, submittedAtUtc);
                db.Add(record);
                db.AddRange(values(record.Id, questions));
                recordIds[index] = record.Id;
            }

            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return recordIds;
    }

    /// <summary>Un <c>POST</c> que crea, con su <c>Idempotency-Key</c>: una nueva, o la que se repite para reintentar.</summary>
    internal static async Task<HttpResponseMessage> PostIdempotentAsync(HttpClient client, string url, object body, Guid? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", (key ?? Guid.NewGuid()).ToString("D"));
        return await client.SendAsync(request, Ct);
    }

    /// <summary>
    /// Espera a que <paramref name="count"/> transacciones esperen el advisory lock de esa clave (<c>hashtextextended</c>, como
    /// <c>AcquireAdvisoryLocksAsync</c> y la barrera de archivos): así una prueba sabe que dos pedidos llegaron al lock a la vez.
    /// </summary>
    internal static async Task WaitForLockWaitersAsync(ApiFactory factory, string key, int count)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            await using var command = new NpgsqlCommand("""
                SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted
                AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
                AND ((classid::bigint << 32) | objid::bigint) = hashtextextended(@key, 0)
                """, connection);
            command.Parameters.AddWithValue("key", key);
            if ((long)(await command.ExecuteScalarAsync(deadline.Token))! >= count) return;
            await Task.Delay(50, deadline.Token);
        }
    }

    /// <summary>
    /// Espera a que un pedido quede esperando una fila de <c>tenant."FormDefinitionStates"</c> que tiene otra transacción: así una
    /// prueba sabe en qué orden toma sus locks.
    /// </summary>
    internal static Task WaitForFormStateWaiterAsync(ApiFactory factory, int count = 1) =>
        WaitForRowWaiterAsync(factory, "tenant.\"FormDefinitionStates\"", count);

    /// <summary>
    /// Espera a que <paramref name="count"/> pedidos queden esperando una fila de <paramref name="table"/> que tiene otra transacción:
    /// el primero espera la transacción con la fila tomada, y los que siguen, la fila misma. Así una prueba con dos actores sabe en qué
    /// orden llegan al bloqueo, porque Postgres se los da en ese orden.
    /// </summary>
    internal static async Task WaitForRowWaiterAsync(ApiFactory factory, string table, int count = 1)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            await using var command = new NpgsqlCommand("""
                SELECT count(DISTINCT waiting.pid) FROM pg_locks waiting
                WHERE NOT waiting.granted AND (
                    (waiting.locktype = 'tuple' AND waiting.relation = to_regclass(@table))
                    OR (waiting.locktype = 'transactionid'
                        AND EXISTS (SELECT 1 FROM pg_locks row_lock WHERE row_lock.pid = waiting.pid AND row_lock.locktype = 'tuple'
                            AND row_lock.relation = to_regclass(@table))))
                """, connection);
            command.Parameters.AddWithValue("table", table);
            if ((long)(await command.ExecuteScalarAsync(deadline.Token))! >= count) return;
            await Task.Delay(50, deadline.Token);
        }
    }

    /// <summary>Toma la fila del estado de un formulario en una transacción propia, como una publicación que todavía no confirmó.</summary>
    internal static async Task<(NpgsqlConnection Connection, NpgsqlTransaction Transaction)> HoldFormStateAsync(ApiFactory factory,
        Guid tenantId, Guid formId, bool fixPrefix = false)
    {
        var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        var transaction = await connection.BeginTransactionAsync(Ct);
        await using (var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, transaction))
        {
            scope.Parameters.AddWithValue("tenant", tenantId.ToString("D"));
            await scope.ExecuteScalarAsync(Ct);
        }

        await using var command = new NpgsqlCommand(fixPrefix
            ? """UPDATE tenant."FormDefinitionStates" SET "PrefixLockedAtUtc" = now() WHERE "TenantId" = @tenant AND "DefinitionId" = @form"""
            : """SELECT 1 FROM tenant."FormDefinitionStates" WHERE "TenantId" = @tenant AND "DefinitionId" = @form FOR UPDATE""",
            connection, transaction);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("form", formId);
        Assert.Equal(1, fixPrefix ? await command.ExecuteNonQueryAsync(Ct) : (int)(await command.ExecuteScalarAsync(Ct))!);
        return (connection, transaction);
    }

    /// <summary>Toma el advisory lock de esa clave en una transacción propia, que lo tiene hasta que se confirma o se descarta.</summary>
    internal static async Task<(NpgsqlConnection Connection, NpgsqlTransaction Transaction)> HoldLockAsync(ApiFactory factory, string key)
    {
        var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        var transaction = await connection.BeginTransactionAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", connection, transaction);
        command.Parameters.AddWithValue("key", key);
        await command.ExecuteNonQueryAsync(Ct);
        return (connection, transaction);
    }

    /// <summary>
    /// Corre el servicio de los datos de las personas (E16) como esa cuenta, con la organización en el alcance: un dato o los valores
    /// de una persona para las pruebas que solo los necesitan sembrados.
    /// </summary>
    internal static async Task<T> PersonDataAsync<T>(ApiFactory factory, Guid tenantId, Guid userId,
        Func<IFormPersonDataService, Task<Result<T>>> run)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var accessor = services.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", userId.ToString("D"))], "test")),
        };
        try
        {
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId, TenantKind.Business);
            var result = await run(services.GetRequiredService<IFormPersonDataService>());
            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
            return result.Value;
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    /// <summary>
    /// Pone en la primera pregunta del borrador de un formulario el filtro según quien lo recibe de ese dato (E16), como lo deja la B7
    /// en el jsonb: así un dato queda en uso sin armar el catálogo con su campo «Filtro».
    /// </summary>
    internal static async Task UseInDraftAsync(ApiFactory factory, Guid tenantId, Guid formId, Guid personDataId)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT set_config('app.tenant_id', @tenant, false);
            UPDATE tenant."FormDefinitions" SET "Draft" = jsonb_set("Draft", '{questions,0,recipientFilters}', @filters::jsonb)
            WHERE "Id" = @form
            """, connection);
        command.Parameters.AddWithValue("tenant", tenantId.ToString());
        command.Parameters.AddWithValue("form", formId);
        command.Parameters.AddWithValue("filters",
            $$"""[{"fieldId": "{{Guid.NewGuid():D}}", "mode": "recipient", "personDataId": "{{personDataId:D}}"}]""");
        Assert.True(await command.ExecuteNonQueryAsync(Ct) > 0, "No se encontró el borrador que filtra.");
    }
}
