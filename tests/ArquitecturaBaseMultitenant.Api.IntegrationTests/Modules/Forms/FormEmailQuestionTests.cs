using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class FormEmailQuestionTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Email_answer_is_typed_in_storage_and_shared_by_visibility_filters_detail_and_the_sheet()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Formulario de contacto");
        using var owner = client;
        var (formId, versionId, emailId, detailsId) = await PublishAsync(tenantId, ownerId);
        var records = $"{FormsTestData.Forms}/{formId:D}/records";
        using var malformed = await SubmitAsync("dirección sin arroba", "No se guarda");
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        var problem = await malformed.Content.ReadAsStringAsync(Ct);
        Assert.Contains($"questions.{emailId:D}", problem, StringComparison.Ordinal);
        Assert.Contains("Users.Email.Invalid", problem, StringComparison.Ordinal);

        var first = await SendAsync("  ANA@Ñandú.com.ar  ", "Pregunta visible");
        var second = await SendAsync("otra@example.test", "Pregunta oculta");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var db = services.GetRequiredService<ApplicationDbContext>();
            var stored = await db.Set<FormRecordValue>().AsNoTracking().Where(row => row.RecordId == first && row.FieldId == emailId).SingleAsync(Ct);
            Assert.Equal(FormQuestionType.Email, stored.Type);
            Assert.Equal("ana@xn--and-6ma2c.com.ar", stored.TextValue);
            Assert.False(await db.Set<FormRecordValue>().AnyAsync(row => row.RecordId == second && row.FieldId == detailsId, Ct));
        }

        await AssertSingleMatchAsync(FormConditionOperators.EqualTo, "ANA@ÑANDÚ.COM.AR");
        await AssertSingleMatchAsync(FormConditionOperators.Contains, "aNa");
        var detail = await owner.GetFromJsonAsync<JsonElement>($"{records}/{first:D}", Ct);
        var values = detail.GetProperty("values");
        Assert.Equal("ana@ñandú.com.ar", values.GetProperty(emailId.ToString("D")).GetProperty("text").GetString());
        Assert.Equal("Pregunta visible", values.GetProperty(detailsId.ToString("D")).GetProperty("text").GetString());

        using var exported = await owner.PostAsJsonAsync(records + "/export", new { }, Ct);
        Assert.Equal(HttpStatusCode.OK, exported.StatusCode);
        await using var spreadsheet = await exported.Content.ReadAsStreamAsync(Ct);
        using var workbook = new XLWorkbook(spreadsheet);
        var cells = Assert.Single(workbook.Worksheets).CellsUsed().Select(cell => cell.GetString()).ToArray();
        Assert.Contains("ana@ñandú.com.ar", cells);
        Assert.DoesNotContain("Pregunta oculta", cells);

        async Task AssertSingleMatchAsync(string @operator, string value)
        {
            using var response = await owner.PostAsJsonAsync(records + "/search", new
            {
                filters = new { conditions = new[] { new { fieldId = emailId, @operator, values = new[] { value } } } },
            }, Ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(first, Assert.Single(body.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        }

        async Task<Guid> SendAsync(string email, string details)
        {
            using var response = await SubmitAsync(email, details);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return Assert.IsType<FormEntrySubmittedResponse>(await response.Content.ReadFromJsonAsync<FormEntrySubmittedResponse>(Ct)).RecordId;
        }

        async Task<HttpResponseMessage> SubmitAsync(string email, string details)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, records);
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            request.Content = new MultipartFormDataContent
            {
                { new StringContent(versionId.ToString("D")), "versionId" },
                { new StringContent(JsonSerializer.Serialize(new[] { new { fieldId = emailId, value = email },
                    new { fieldId = detailsId, value = details } })), "answers" },
            };
            return await owner.SendAsync(request, Ct);
        }
    }

    [Fact]
    public void The_editor_rejects_an_email_question_as_a_row_member()
    {
        var blockId = Guid.NewGuid();
        var block = Question(FormQuestionType.Rows, "Ítems") with { ClientFieldId = blockId, Rows = new(0, 2) };
        var email = Question(FormQuestionType.Email, "Correo") with { RowsOf = blockId };

        var result = FormDefinition.Create("Pedidos", "PED", FormAudience.Employees, "Enviar", [block, email], []);

        Assert.True(result.IsFailure);
        Assert.Equal(FormDraftErrors.RowsInvalid(1).Code, result.Error.Code);
    }

    [Fact]
    public async Task The_answer_recipient_accepts_an_email_question_and_rejects_plain_text()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Correo de una respuesta");
        using var owner = client;
        var (formId, _, emailId, textId) = await PublishAsync(tenantId, ownerId);
        using var rejected = await SaveRuleAsync(owner, textId);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        using var editor = await FormsTestData.MemberAsync(factory, tenantId, Permissions.Forms.RulesManage);
        using var forbidden = await SaveRuleAsync(editor, emailId);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Contains("Forms.Rules.RecordsReadRequired", await forbidden.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        using var accepted = await SaveRuleAsync(owner, emailId);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        Task<HttpResponseMessage> SaveRuleAsync(HttpClient actor, Guid fieldId) => actor.PutAsJsonAsync($"{FormsTestData.Forms}/{formId:D}/rules", new
        {
            revision = 0,
            rules = new[]
            {
                new
                {
                    @event = "Received", conditions = Array.Empty<object>(),
                    actions = new[] { new { kind = "SendEmail", text = "Recibimos tu consulta.", emailRecipient = new { kind = "Answer", fieldId } } },
                },
            },
        }, Ct);
    }

    private async Task<(Guid Form, Guid Version, Guid Email, Guid Details)> PublishAsync(Guid tenantId, Guid ownerId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var utc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var alias = Guid.NewGuid();
        var email = Question(FormQuestionType.Email, "Correo") with { Required = true, ClientFieldId = alias };
        var details = Question(FormQuestionType.ShortText, "Detalles") with
        {
            VisibleIf = [new(alias, FormConditionOperators.EqualTo, ["Ana@Ñandú.com.ar"])],
        };
        var form = FormDefinition.Create("Contacto", "CON", FormAudience.Employees, "Enviar", [email, details], []).Value;
        var state = FormDefinitionState.Create(form.Id);
        state.LockPrefix(utc);
        var version = FormVersion.Seal(form, 1, ownerId, utc).Value;
        var publication = FormPublication.Create(form.Id, version.Id, ownerId, utc);
        Assert.True(publication.PublishInApp(state, utc).IsSuccess);
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().AddRange(form, state, version, publication);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
        var questions = version.ReadQuestions();
        return (form.Id, version.Id, questions[0].FieldId, questions[1].FieldId);
    }

    private static FormDraftQuestionInput Question(FormQuestionType type, string label) =>
        new(null, type, label, null, false, null, null, null, null, null, null, []);
}
