using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E15 · B9 (57, 263, 264 y precisión 9): el tablero y sus ajustes por HTTP, agrupados en PostgreSQL. Un formulario con dos versiones
/// (la 1 con «Horas», que la 2 retira y suma una fecha, «elegir varias» con siete opciones y un texto) y diez respuestas: nueve en el
/// rango, de un sábado a un jueves en Buenos Aires (la zona del perfil del dueño), con la primera a las 23:30 del sábado (el domingo en
/// UTC) y la segunda a las 00:30 del domingo. Los días van con los vacíos, las semanas del lunes y los meses del primero; una fecha, un
/// texto y una pregunta retirada no tienen tarjeta; «elegir varias» muestra cinco opciones y «Otras», que cuenta una vez a quien eligió
/// dos; quién cargó, cinco personas y «Otras»; las sumas, exactas y sin redondear. Los ajustes son de cada persona, reemplazan todo y
/// se leen sin lo que ya no existe.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormDashboardTests(ApiFactory factory)
{
    private static readonly DateTime StartUtc = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

    // Del sábado 31 de octubre al jueves 5 de noviembre en Buenos Aires (UTC−3), con fin exclusivo.
    private static readonly object Range = new
    {
        fromUtc = new DateTime(2026, 10, 31, 3, 0, 0, DateTimeKind.Utc),
        toUtc = new DateTime(2026, 11, 6, 3, 0, 0, DateTimeKind.Utc),
    };

    private static readonly string[] FaultLabels = ["Frío", "Ruido", "Humo", "Pérdida", "Óxido", "Vibración", "Olor"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Periods_group_in_the_viewers_zone_with_the_empty_days_mondays_and_first_days_and_dates_have_no_card()
    {
        var world = await SeedAsync("Tablero períodos");

        var day = await DashboardAsync(world, "Day");
        Assert.Equal(9, day.GetProperty("total").GetInt32());
        Assert.Equal(["2026-10-31", "2026-11-01", "2026-11-02", "2026-11-03", "2026-11-04", "2026-11-05"], Starts(day));
        Assert.Equal([1, 1, 1, 0, 6, 0], day.GetProperty("buckets").EnumerateArray().Select(bucket => bucket.GetProperty("count").GetInt32()));
        var liters = Assert.Single(day.GetProperty("numbers").EnumerateArray());
        Assert.Equal(world.Liters, liters.GetProperty("fieldId").GetGuid());
        Assert.Equal(2, liters.GetProperty("decimals").GetInt32());
        Assert.Equal(("162.5", "32.5", "0.75", "100.25"), (Text(liters, "sum"), Text(liters, "average"), Text(liters, "min"),
            Text(liters, "max")));
        Assert.Equal(["100.25", "50.5", "0.75", "0", "11", "0"], Totals(liters));
        // Sin tarjeta para la fecha, el texto ni «Horas», que la versión activa retiró.
        Assert.Equal([world.Urgent, world.Faults], day.GetProperty("choices").EnumerateArray().Select(card => card.GetProperty("fieldId").GetGuid()));

        // El domingo 1 está en la semana del lunes 26 de octubre, no en la del lunes 2.
        var week = await DashboardAsync(world, "Week");
        Assert.Equal(["2026-10-26", "2026-11-02"], Starts(week));
        Assert.Equal([2, 7], week.GetProperty("buckets").EnumerateArray().Select(bucket => bucket.GetProperty("count").GetInt32()));
        Assert.Equal(["150.75", "11.75"], Totals(week.GetProperty("numbers")[0]));

        var month = await DashboardAsync(world, "Month");
        Assert.Equal(["2026-10-01", "2026-11-01"], Starts(month));
        Assert.Equal([1, 8], month.GetProperty("buckets").EnumerateArray().Select(bucket => bucket.GetProperty("count").GetInt32()));
        Assert.Equal(["100.25", "62.25"], Totals(month.GetProperty("numbers")[0]));
    }

    [Fact]
    public async Task Choices_and_people_show_five_rows_and_others_with_shares_and_exact_sums()
    {
        var world = await SeedAsync("Tablero repartos");
        var body = await DashboardAsync(world, "Day");
        var choices = body.GetProperty("choices");

        // Sí o no: «true» y «false», que nombra el front; la parte sobre las cuatro que la contestaron y la suma sobre la de ellas.
        var urgent = choices[0];
        Assert.Equal("YesNo", urgent.GetProperty("type").GetString());
        Assert.Equal(4, urgent.GetProperty("answered").GetInt32());
        Assert.True(IsNull(urgent, "others"));
        AssertRows(world, urgent.GetProperty("options"),
            ("true", 3, 0.75m, "101", 0.67m),
            ("false", 1, 0.25m, "50.5", 0.33m));

        // «Elegir varias»: siete opciones, las cinco primeras por cantidad y la más reciente, y «Otras» cuenta una vez a quien eligió
        // las dos que quedan afuera.
        var faults = choices[1];
        Assert.Equal(7, faults.GetProperty("answered").GetInt32());
        var options = faults.GetProperty("options");
        Assert.Equal(5, options.GetArrayLength());
        AssertRows(world, options,
            ("Frío", 3, 0.43m, "51.25", 0.82m),
            ("Humo", 2, 0.29m, "0", 0m),
            ("Ruido", 2, 0.29m, "60.5", 0.97m),
            (Label(options[3]), 1, 0.14m, "1", 0.02m),
            (Label(options[4]), 1, 0.14m, "1", 0.02m));
        Assert.Equal(["Olor", "Vibración"], new[] { Label(options[3]), Label(options[4]) }.Order());
        AssertRows(world, [faults.GetProperty("others")], (string.Empty, 1, 0.14m, "0", 0m));

        // Quién cargó: el dueño, y de las seis personas con una, las cuatro más recientes (una cuenta dada de baja, sin nombre) y
        // «Otras», sobre el total.
        var people = body.GetProperty("respondents");
        Assert.Equal(5, people.GetArrayLength());
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            // El nombre del dueño, el de su cuenta (vacío si no tiene).
            var names = await scope.ServiceProvider.GetRequiredService<IUserDisplayNameReader>().FindAsync([world.OwnerId], Ct);
            Assert.Equal(names.GetValueOrDefault(world.OwnerId) ?? string.Empty, Label(people[0]));
        }

        AssertRows(world, people,
            (Label(people[0]), 3, 0.33m, "151.5", 0.93m),
            (string.Empty, 1, 0.11m, "0", 0m),
            (string.Empty, 1, 0.11m, "0", 0m),
            (string.Empty, 1, 0.11m, "1", 0.01m),
            (string.Empty, 1, 0.11m, "0", 0m));
        AssertRows(world, [body.GetProperty("respondentsOthers")], (string.Empty, 2, 0.22m, "10", 0.06m));

        // Cada persona dice si cargó una cuenta o un cliente, así el front nombra a la que llega sin nombre como la planilla: la
        // cuenta dada de baja es «Member» y los clientes sin nombre, «Contact». Una opción y las dos «Otras» no lo dicen.
        Assert.Equal(["Member", "Contact", "Member", "Contact", "Contact"],
            people.EnumerateArray().Select(row => row.GetProperty("kind").GetString()));
        Assert.True(IsNull(body.GetProperty("respondentsOthers"), "kind"));
        Assert.True(IsNull(options[0], "kind"));
        Assert.True(IsNull(faults.GetProperty("others"), "kind"));
    }

    [Fact]
    public async Task Without_records_there_are_no_periods_nor_rows_and_huge_sums_stay_exact()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Tablero vacío");
        using var _ = client;
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        FormDefinition definition = null!;
        Guid versionId = default;
        IReadOnlyList<FormDraftQuestion> questions = [];
        await SaveAsync(services, () =>
        {
            definition = FormDefinition.Create("Carga", "CAR", FormAudience.Both, "Enviar",
                [Input(FormQuestionType.Number, "Toneladas", decimals: 2), Input(FormQuestionType.YesNo, "Seco")], []).Value;
            var state = FormDefinitionState.Create(definition.Id);
            state.LockPrefix(StartUtc);
            db.Add(definition);
            db.Add(state);
            var version = Publish(db, definition, state, 1, ownerId);
            (versionId, questions) = (version.Id, FormDraft.QuestionsFromJson(version.QuestionsJson));
        });
        var world = new World(client, tenantId, ownerId, definition.Id, questions, questions);

        var empty = await DashboardAsync(world, "Day", new { });
        Assert.Equal(0, empty.GetProperty("total").GetInt32());
        Assert.Empty(empty.GetProperty("buckets").EnumerateArray());
        var tons = Assert.Single(empty.GetProperty("numbers").EnumerateArray());
        Assert.Equal("0", Text(tons, "sum"));
        Assert.True(IsNull(tons, "average") && IsNull(tons, "min") && IsNull(tons, "max"));
        Assert.Empty(tons.GetProperty("buckets").EnumerateArray());
        var dry = Assert.Single(empty.GetProperty("choices").EnumerateArray());
        Assert.Equal(0, dry.GetProperty("answered").GetInt32());
        Assert.Empty(dry.GetProperty("options").EnumerateArray());
        Assert.True(IsNull(dry, "others"));
        Assert.Empty(empty.GetProperty("respondents").EnumerateArray());
        Assert.True(IsNull(empty, "respondentsOthers"));
        // Un rango que termina en el primer instante que existe no rompe: no hay nada antes.
        var first = await DashboardAsync(world, "Month",
            new { received = new { toUtc = DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc) } });
        Assert.Equal(0, first.GetProperty("total").GetInt32());

        // Tres cargas de 18 cifras enteras suman 19, sin redondear ni perder los centavos.
        var submittedAtUtc = new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);
        await SaveAsync(services, () =>
        {
            for (var number = 1; number <= 3; number++)
            {
                var record = FormRecord.CreateMember(definition.Id, versionId, number, $"whatsapp:{Guid.CreateVersion7():D}", "whatsapp",
                    ownerId, [], submittedAtUtc, submittedAtUtc);
                db.Add(record);
                db.Add(FormRecordValue.ForNumber(record.Id, questions[0].FieldId, 999999999999999999.99m));
            }
        });

        var huge = await DashboardAsync(world, "Day", new
        {
            received = new
            {
                fromUtc = new DateTime(2026, 11, 10, 3, 0, 0, DateTimeKind.Utc),
                toUtc = new DateTime(2026, 11, 11, 3, 0, 0, DateTimeKind.Utc),
            },
        });
        tons = huge.GetProperty("numbers")[0];
        Assert.Equal(("2999999999999999999.97", "999999999999999999.99"), (Text(tons, "sum"), Text(tons, "average")));
        Assert.Equal(["2999999999999999999.97"], Totals(tons));
        AssertRows(world, huge.GetProperty("respondents"), (Label(huge.GetProperty("respondents")[0]), 3, 1m, "2999999999999999999.97", 1m));
    }

    [Fact]
    public async Task Settings_are_per_person_replace_everything_skip_what_left_and_reject_more_than_100_keys()
    {
        var world = await SeedAsync("Tablero ajustes");
        var url = $"{FormsTestData.Forms}/{world.FormId}/dashboard-settings";

        var initial = await world.Client.GetFromJsonAsync<JsonElement>(url, Ct);
        Assert.Empty(initial.GetProperty("hiddenCards").EnumerateArray());
        Assert.Empty(initial.GetProperty("countBy").EnumerateObject());

        // «Horas» ya no está en la versión activa: su tarjeta y su suma se guardan, pero no se leen.
        await PutAsync(world.Client, url, HttpStatusCode.NoContent, new
        {
            hiddenCards = new[] { "received", $"number:{world.Hours:D}" },
            countBy = new Dictionary<string, string>
            {
                [$"choice:{world.Urgent:D}"] = $"sum:{world.Liters:D}",
                ["respondents"] = $"sum:{world.Hours:D}",
            },
        });
        var saved = await world.Client.GetFromJsonAsync<JsonElement>(url, Ct);
        Assert.Equal(["received"], saved.GetProperty("hiddenCards").EnumerateArray().Select(card => card.GetString()));
        var countBy = Assert.Single(saved.GetProperty("countBy").EnumerateObject());
        Assert.Equal(($"choice:{world.Urgent:D}", $"sum:{world.Liters:D}"), (countBy.Name, countBy.Value.GetString()));

        // Son de cada persona: otra que ve las respuestas tiene los suyos.
        using var other = await FormsTestData.MemberAsync(factory, world.TenantId, Permissions.Forms.RecordsRead);
        var others = await other.GetFromJsonAsync<JsonElement>(url, Ct);
        Assert.Empty(others.GetProperty("hiddenCards").EnumerateArray());

        // El PUT reemplaza todo.
        await PutAsync(world.Client, url, HttpStatusCode.NoContent, new { hiddenCards = Array.Empty<string>(), countBy = new { } });
        var cleared = await world.Client.GetFromJsonAsync<JsonElement>(url, Ct);
        Assert.Empty(cleared.GetProperty("hiddenCards").EnumerateArray());
        Assert.Empty(cleared.GetProperty("countBy").EnumerateObject());

        var tooMany = await PutAsync(world.Client, url, HttpStatusCode.BadRequest, new
        {
            hiddenCards = Enumerable.Range(0, 60).Select(index => $"card-{index}").ToArray(),
            countBy = Enumerable.Range(0, 41).ToDictionary(index => $"choice:{index}", _ => "count"),
        });
        Assert.Equal(FormDashboardErrors.SettingsInvalidCode, tooMany.GetProperty("code").GetString());
        var badMetric = await PutAsync(world.Client, url, HttpStatusCode.BadRequest, new
        {
            hiddenCards = Array.Empty<string>(),
            countBy = new Dictionary<string, string> { ["respondents"] = "sum:litros" },
        });
        Assert.Equal(FormDashboardErrors.SettingsInvalidCode, badMetric.GetProperty("code").GetString());
        await PutAsync(world.Client, url, HttpStatusCode.BadRequest, new { countBy = new { } });

        // Un formulario de otra organización, o uno inventado, no existe; sin «ver respuestas» no se entra.
        var (stranger, _, _) = await FormsTestData.BusinessAsync(factory, "Tablero ajeno");
        using (stranger)
        {
            using var foreignGet = await stranger.GetAsync(url, Ct);
            Assert.Equal(HttpStatusCode.NotFound, foreignGet.StatusCode);
            await PutAsync(stranger, url, HttpStatusCode.NotFound, new { hiddenCards = Array.Empty<string>(), countBy = new { } });
            using var foreignDashboard = await stranger.PostAsJsonAsync($"{FormsTestData.Forms}/{world.FormId}/records/dashboard", new { }, Ct);
            Assert.Equal(HttpStatusCode.NotFound, foreignDashboard.StatusCode);
        }

        await PutAsync(world.Client, $"{FormsTestData.Forms}/{Guid.NewGuid()}/dashboard-settings", HttpStatusCode.NotFound,
            new { hiddenCards = Array.Empty<string>(), countBy = new { } });
        using var reader = await FormsTestData.MemberAsync(factory, world.TenantId, Permissions.Forms.Read);
        using var forbidden = await reader.PostAsJsonAsync($"{FormsTestData.Forms}/{world.FormId}/records/dashboard", new { }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using var forbiddenSettings = await reader.GetAsync(url, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenSettings.StatusCode);
    }

    /// <summary>
    /// La misma persona guarda sus ajustes por primera vez desde dos pestañas a la vez: los dos pedidos esperan el candado de su
    /// cuenta y formulario, así el segundo ve la fila del primero y la reemplaza, en vez de insertar otra y chocar con la clave.
    /// </summary>
    [Fact]
    public async Task Two_first_saves_at_once_wait_for_the_settings_lock_and_both_save_one_row()
    {
        var world = await SeedAsync("Tablero a la vez");
        var url = $"{FormsTestData.Forms}/{world.FormId}/dashboard-settings";
        var key = AdvisoryLockKeys.For(world.TenantId, "forms-dashboard-settings",
            FormattableString.Invariant($"{world.OwnerId:N}:{world.FormId:N}"));

        var (connection, transaction) = await FormsTestData.HoldLockAsync(factory, key);
        Task<HttpResponseMessage> first, second;
        await using (connection)
        await using (transaction)
        {
            first = world.Client.PutAsJsonAsync(url, new { hiddenCards = new[] { "received" }, countBy = new { } }, Ct);
            second = world.Client.PutAsJsonAsync(url, new { hiddenCards = new[] { "respondents" }, countBy = new { } }, Ct);
            await FormsTestData.WaitForLockWaitersAsync(factory, key, 2);
            Assert.False(first.IsCompleted || second.IsCompleted, "Ninguno guarda mientras otro tiene los ajustes.");
            await transaction.CommitAsync(Ct);
        }

        using var firstResponse = await first;
        using var secondResponse = await second;
        Assert.True(firstResponse.StatusCode == HttpStatusCode.NoContent, await firstResponse.Content.ReadAsStringAsync(Ct));
        Assert.True(secondResponse.StatusCode == HttpStatusCode.NoContent, await secondResponse.Content.ReadAsStringAsync(Ct));
        var saved = await world.Client.GetFromJsonAsync<JsonElement>(url, Ct);
        Assert.Contains(Assert.Single(saved.GetProperty("hiddenCards").EnumerateArray()).GetString(), new[] { "received", "respondents" });
    }

    private static Task<JsonElement> DashboardAsync(World world, string period) =>
        DashboardAsync(world, period, new { received = Range });

    private static async Task<JsonElement> DashboardAsync(World world, string period, object filters)
    {
        using var response = await world.Client.PostAsJsonAsync($"{FormsTestData.Forms}/{world.FormId}/records/dashboard",
            new { filters, period }, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, text);
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private static async Task<JsonElement> PutAsync(HttpClient client, string url, HttpStatusCode expected, object body)
    {
        using var response = await client.PutAsJsonAsync(url, body, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {text}");
        if (text.Length == 0) return default;
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    // Cada fila con su etiqueta, su cantidad y su parte, y la suma de «Litros» con su parte: la única pregunta de número activa.
    private static void AssertRows(World world, IEnumerable<JsonElement> rows,
        params (string Label, int Count, decimal Share, string Sum, decimal SumShare)[] expected)
    {
        var actual = rows.Select(row =>
        {
            var sums = row.GetProperty("sums").EnumerateObject().ToArray();
            var sumShares = row.GetProperty("sumShares").EnumerateObject().ToArray();
            Assert.Equal([world.Liters.ToString("D")], sums.Select(sum => sum.Name));
            Assert.Equal([world.Liters.ToString("D")], sumShares.Select(share => share.Name));
            return (Label(row), row.GetProperty("count").GetInt32(), row.GetProperty("share").GetDecimal(), sums[0].Value.GetString()!,
                sumShares[0].Value.GetDecimal());
        }).ToArray();
        Assert.Equal(expected, actual);
    }

    private static void AssertRows(World world, JsonElement rows,
        params (string Label, int Count, decimal Share, string Sum, decimal SumShare)[] expected) =>
        AssertRows(world, rows.EnumerateArray(), expected);

    private static string Label(JsonElement row) => row.GetProperty("label").GetString()!;

    private static string? Text(JsonElement element, string name) =>
        IsNull(element, name) ? null : element.GetProperty(name).GetString();

    private static bool IsNull(JsonElement element, string name) =>
        !element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null;

    private static string[] Starts(JsonElement dashboard) =>
        [.. dashboard.GetProperty("buckets").EnumerateArray().Select(bucket => bucket.GetProperty("start").GetString()!)];

    private static string[] Totals(JsonElement number) =>
        [.. number.GetProperty("buckets").EnumerateArray().Select(bucket => bucket.GetProperty("total").GetString()!)];

    // v1: Litros, Urgente y Horas. v2 (activa): Litros, una fecha, Urgente, Fallas (elegir varias, siete opciones) y un texto, sin Horas.
    // R1 es de la v1; R2 a R10, de la v2. R10 queda afuera del rango.
    private async Task<World> SeedAsync(string name)
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, name);
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        FormDefinition definition = null!;
        IReadOnlyList<FormDraftQuestion> v1 = [], v2 = [];
        Guid v1Id = default, v2Id = default;
        await SaveAsync(services, () =>
        {
            definition = FormDefinition.Create("Cosecha", "COS", FormAudience.Both, "Enviar",
            [
                Input(FormQuestionType.Number, "Litros", decimals: 2),
                Input(FormQuestionType.YesNo, "Urgente"),
                Input(FormQuestionType.Number, "Horas", decimals: 0),
            ], []).Value;
            var state = FormDefinitionState.Create(definition.Id);
            state.LockPrefix(StartUtc);
            db.Add(definition);
            db.Add(state);
            var first = Publish(db, definition, state, 1, ownerId);
            v1 = FormDraft.QuestionsFromJson(first.QuestionsJson);
            Assert.True(definition.SaveDraft("Cosecha", "COS", FormAudience.Both, "Enviar",
            [
                Keep(v1[0]),
                Input(FormQuestionType.Date, "Fecha"),
                Keep(v1[1]),
                Input(FormQuestionType.MultiChoice, "Fallas", minSelections: 0, maxSelections: FaultLabels.Length,
                    options: [.. FaultLabels.Select(label => new FormDraftChoiceInput(null, label))]),
                Input(FormQuestionType.ShortText, "Notas", maxLength: 80),
            ], [], isPrefixLocked: true, v1.Select(question => question.FieldId).ToHashSet()).IsSuccess);
            var second = Publish(db, definition, state, 2, ownerId);
            v2 = FormDraft.QuestionsFromJson(second.QuestionsJson);
            (v1Id, v2Id) = (first.Id, second.Id);
        });

        var world = new World(client, tenantId, ownerId, definition.Id, v1, v2);
        await SaveAsync(services, () =>
        {
            var at = (int day, int hour, int minute) => new DateTime(2026, 11, day, hour, minute, 0, DateTimeKind.Utc);
            world.Add(db, 1, v1Id, null, at(1, 2, 30), record =>
                [Liters(record, 100.25m), Urgent(record, true), FormRecordValue.ForNumber(record, world.Hours, 5m)]);
            world.Add(db, 2, v2Id, null, at(1, 3, 30), record =>
            [
                Liters(record, 50.5m), Urgent(record, false), world.Fault(record, 0, 0), world.Fault(record, 1, 1),
                FormRecordValue.ForDate(record, world.Date, new DateOnly(2026, 11, 1)),
            ]);
            world.Add(db, 3, v2Id, null, at(2, 12, 0), record => [Liters(record, 0.75m), Urgent(record, true), world.Fault(record, 0, 0)]);
            world.Add(db, 4, v2Id, Guid.NewGuid(), at(4, 12, 0), record =>
                [Urgent(record, true), world.Fault(record, 0, 0), world.Fault(record, 1, 2)]);
            world.Add(db, 5, v2Id, Guid.NewGuid(), at(4, 13, 0), record => [world.Fault(record, 0, 1), Liters(record, 10m)]);
            world.Add(db, 6, v2Id, Guid.NewGuid(), at(4, 14, 0), record => [world.Fault(record, 0, 4), world.Fault(record, 1, 3)]);
            world.Add(db, 7, v2Id, Guid.NewGuid(), at(4, 15, 0), record =>
                [world.Fault(record, 0, 5), world.Fault(record, 1, 6), Liters(record, 1m)]);
            world.Add(db, 8, v2Id, Guid.Empty, at(4, 16, 0), record => []);
            world.Add(db, 9, v2Id, Guid.NewGuid(), at(4, 17, 0), record => [world.Fault(record, 0, 2)]);
            world.Add(db, 10, v2Id, null, at(20, 12, 0), record => [Liters(record, 1000m)]);

            FormRecordValue Liters(Guid record, decimal value) => FormRecordValue.ForNumber(record, world.Liters, value);
            FormRecordValue Urgent(Guid record, bool value) => FormRecordValue.ForYesNo(record, world.Urgent, value);
        });
        return world;
    }

    private static async Task SaveAsync(IServiceProvider services, Action work)
    {
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            work();
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
    }

    private static FormVersion Publish(ApplicationDbContext db, FormDefinition definition, FormDefinitionState state, int number,
        Guid ownerId)
    {
        var nowUtc = StartUtc.AddMinutes(-60 + number);
        var version = FormVersion.Seal(definition, number, ownerId, nowUtc).Value;
        var publication = FormPublication.Create(definition.Id, version.Id, ownerId, nowUtc);
        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.PublishAndActivate(state, nowUtc).IsSuccess);
        db.Add(version);
        db.Add(publication);
        return version;
    }

    private static FormDraftQuestionInput Input(FormQuestionType type, string label, int? maxLength = null, int? decimals = null,
        int? minSelections = null, int? maxSelections = null, IReadOnlyList<FormDraftChoiceInput>? options = null) =>
        new(null, type, label, Help: null, Required: false, maxLength, decimals, minSelections, maxSelections, CatalogId: null,
            Presentation: null, options ?? []);

    private static FormDraftQuestionInput Keep(FormDraftQuestion question) =>
        new(question.FieldId, question.Type, question.Label, question.Help, question.Required, question.MaxLength, question.Decimals,
            question.MinSelections, question.MaxSelections, question.CatalogId, question.Presentation,
            [.. question.Options.Select(option => new FormDraftChoiceInput(option.ChoiceId, option.Label))]);

    private sealed record World(HttpClient Client, Guid TenantId, Guid OwnerId, Guid FormId, IReadOnlyList<FormDraftQuestion> V1,
        IReadOnlyList<FormDraftQuestion> V2)
    {
        public Guid Liters => V1[0].FieldId;
        public Guid Urgent => V1[1].FieldId;
        public Guid Hours => V1[2].FieldId;
        public Guid Date => V2[1].FieldId;
        public Guid Faults => V2[3].FieldId;

        public FormRecordValue Fault(Guid record, short position, int option)
        {
            var choice = V2[3].Options[option];
            return FormRecordValue.ForChoice(record, Faults, FormQuestionType.MultiChoice, position, choice.ChoiceId, choice.Label);
        }

        // Sin contacto, la carga es del dueño; con Guid.Empty, de una cuenta dada de baja; con un id, de un cliente sin nombre.
        public void Add(ApplicationDbContext db, int number, Guid versionId, Guid? contactId, DateTime submittedAtUtc,
            Func<Guid, FormRecordValue[]> values)
        {
            var sourceKey = $"whatsapp:{Guid.CreateVersion7():D}";
            var record = contactId is { } contact && contact != Guid.Empty
                ? FormRecord.CreateContact(FormId, versionId, number, sourceKey, "whatsapp", contact, submittedAtUtc, submittedAtUtc)
                : FormRecord.CreateMember(FormId, versionId, number, sourceKey, "whatsapp", OwnerId, [], submittedAtUtc, submittedAtUtc);
            if (contactId == Guid.Empty) record.ForgetRespondent();
            db.Add(record);
            db.AddRange(values(record.Id));
        }
    }
}
