using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.Modules.Forms;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormsContractExamplesTests
{
    private const string CorrectionsOptions = "/correction/questions/{fieldId}/options";
    private const string ExecutionRetry = "/executions/{executionId}/retry";
    private const string RecipientRetry = "/executions/{executionId}/recipients/{recipientId}/retry";

    private async Task RecordCorrectionAccessErrorsAsync(WebApplicationFactory<Program> host, Guid tenantId, Guid form,
        Guid version, Guid question)
    {
        using var member = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, member, Ct);
        await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        await AccountJourney.AuthorizeAsync(member, "business", Ct, tenantId);
        var record = await AddExampleRecordAsync(host.Services, tenantId, account.UserId, form, version);
        var permissions = host.Services.GetRequiredService<EntryExamplePermissions>();
        var original = _client;
        permissions.StaleRecordPermissionsFor = account.UserId;
        _client = member;
        try
        {
            foreach (var own in new[] { true, false })
            {
                var sample = new WorkflowExample(form, record.Id, own);
                await WorkflowGetAsync(sample, "Preparar corrección sin el permiso vigente", "/correction");
                await WorkflowGetAsync(sample, "Opciones de corrección sin el permiso vigente", CorrectionsOptions, OptionsUrl(question));
                await CorrectionExampleAsync(sample, "Corregir sin el permiso vigente", version, record.Version);
                await WorkflowPostAsync(sample, "Anular sin el permiso vigente", "/void", new { version = record.Version, reason = "Cancelado" });
            }
        }
        finally
        {
            _client = original;
            permissions.StaleRecordPermissionsFor = null;
        }
    }

    private async Task RecordUnpublishedCorrectionExamplesAsync(IServiceProvider services, Guid tenantId, Guid ownerId,
        Guid form, Guid version, Guid question)
    {
        var sample = await AddExampleRecordAsync(services, tenantId, ownerId, form, version);
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        using var tenant = provider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = provider.GetRequiredService<ApplicationDbContext>();
        var work = provider.GetRequiredService<IUnitOfWork>();
        await work.ExecuteInTransactionAsync(async ct =>
        {
            // Una respuesta histórica quedó guardada pero su versión activa dejó de estar disponible.
            var state = await db.Set<FormDefinitionState>().SingleAsync(item => item.DefinitionId == form, ct);
            db.Entry(state).Property(item => item.ActiveVersionId).CurrentValue = null;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        foreach (var own in new[] { true, false })
        {
            var row = new WorkflowExample(form, sample.Id, own);
            await WorkflowGetAsync(row, "Preparar corrección sin una versión publicada", "/correction");
            await WorkflowGetAsync(row, "Opciones de corrección sin una versión publicada", CorrectionsOptions, OptionsUrl(question));
            await CorrectionExampleAsync(row, "Corregir sin una versión publicada", version, sample.Version);
        }
    }

    private async Task RecordCorrectionExamplesAsync(IServiceProvider services, Guid tenantId, Guid ownerId, Guid form, Guid version,
        Guid record, Guid[] fields)
    {
        var question = fields[0];
        object[] answers = [new { fieldId = fields[1], rows = new object[][] { [new { fieldId = fields[2], value = "3.500" }] } }];
        var approved = await AddExampleRecordAsync(services, tenantId, ownerId, form, version, approved: true);
        var organizationRecord = await AddExampleRecordAsync(services, tenantId, ownerId, form, version);
        foreach (var own in new[] { true, false })
        {
            var sample = new WorkflowExample(form, own ? record : organizationRecord.Id, own);
            var correction = await WorkflowGetAsync(sample, "Preparar la corrección", "/correction");
            var recordVersion = correction.GetProperty("version").GetUInt32();
            await RecordWorkflowReadsAsync(sample, question);
            await RecordCorrectionWritesAsync(sample, version, recordVersion, question, answers);

            var saved = await CorrectionExampleAsync(sample, "Guardar la corrección", version, recordVersion, answers);
            var replacement = sample with { RecordId = saved.GetProperty("recordId").GetGuid() };
            await WorkflowGetAsync(replacement, "Historial de la respuesta corregida", "/history");
            await RecordInactiveWorkflowAsync(sample, version, recordVersion, question, "reemplazada");

            var current = saved.GetProperty("version").GetUInt32();
            await WorkflowPostAsync(replacement, "Anular la respuesta corregida", "/void", new { version = current, reason = "Pedido cancelado" });
            await RecordInactiveWorkflowAsync(replacement, version, current, question, "anulada");
        }

        var decided = new WorkflowExample(form, approved.Id, Own: true);
        await RecordInactiveWorkflowAsync(decided, version, approved.Version, question, "aprobada");
        var correctedApproval = await CorrectionExampleAsync(decided with { Own = false }, "Corregir una respuesta aprobada desde la organización",
            version, approved.Version, answers);
        var correctedId = correctedApproval.GetProperty("recordId").GetGuid();
        var approvedFromOrganization = await WorkflowGetAsync(new WorkflowExample(form, correctedId, Own: false),
            "Corrección con la aprobación anterior", "");
        Assert.False(string.IsNullOrWhiteSpace(approvedFromOrganization.GetProperty("previousApproval").GetProperty("name").GetString()));
        var ownApproval = await WorkflowGetAsync(new WorkflowExample(form, correctedId, Own: true),
            "Corrección propia con la aprobación anterior", "");
        Assert.False(ownApproval.GetProperty("previousApproval").TryGetProperty("name", out var approver) &&
            approver.ValueKind != JsonValueKind.Null);
        await RecordCorrectionUploadErrorsAsync(services, tenantId, ownerId, new WorkflowExample(form, organizationRecord.Id, Own: false), version);
    }

    private async Task RecordWorkflowReadsAsync(WorkflowExample sample, Guid question)
    {
        var missing = sample with { RecordId = Guid.NewGuid() };
        foreach (var (suffix, description) in new[] { ("/correction", "Preparar corrección"), ("/history", "Leer historial"), ("/pdf", "Descargar PDF") })
            await WorkflowGetAsync(missing, description + " de una respuesta que no existe", suffix);
        await WorkflowGetAsync(sample, "Historial con tamaño de página inválido", "/history", "/history?pageSize=0");
        await WorkflowGetAsync(sample, "PDF con identificador mal formado", "/pdf", "/pdf?documentId=no-es-un-id");
        await WorkflowGetAsync(sample, "La respuesta aún no tiene PDF", "/pdf");

        var options = OptionsUrl(question);
        await WorkflowGetAsync(sample, "Opciones para corregir una lista", CorrectionsOptions, options);
        await WorkflowGetAsync(sample, "Opciones con tamaño inválido", CorrectionsOptions, options + "?pageSize=0");
        await WorkflowGetAsync(sample, "Opciones para una pregunta que no existe", CorrectionsOptions, OptionsUrl(Guid.NewGuid()));
        await WorkflowGetAsync(missing, "Opciones para una respuesta que no existe", CorrectionsOptions, options);
    }

    private async Task RecordCorrectionWritesAsync(WorkflowExample sample, Guid version, uint recordVersion, Guid question, object[] answers)
    {
        var missing = sample with { RecordId = Guid.NewGuid() };
        await CorrectionExampleAsync(missing, "Corregir una respuesta que no existe", version, recordVersion);
        await CorrectionExampleAsync(sample, "Corregir con una versión mal formada", version, recordVersion, malformedVersion: true);
        await CorrectionExampleAsync(sample, "Corregir una fila que cambió", version, recordVersion + 1);
        await CorrectionExampleAsync(sample, "Corregir sin motivo", version, recordVersion, reason: string.Empty);
        await CorrectionExampleAsync(sample, "Corregir con un motivo demasiado largo", version, recordVersion, reason: new string('a', 501));
        await CorrectionExampleAsync(sample, "Corregir con una versión anterior del formulario", Guid.NewGuid(), recordVersion);
        await CorrectionExampleAsync(sample, "Corregir con una opción retirada", version, recordVersion,
            [new { fieldId = question, value = Guid.NewGuid() }, .. answers]);
        await CorrectionExampleAsync(sample, "Corregir con respuestas inválidas", version, recordVersion,
            [new { fieldId = Guid.NewGuid(), value = "Sí" }]);

        await WorkflowPostAsync(missing, "Anular una respuesta que no existe", "/void", new { version = recordVersion, reason = "Cancelado" });
        await WorkflowPostAsync(sample, "Anular con una versión mal formada", "/void", new { version = "inválida", reason = "Cancelado" });
        await WorkflowPostAsync(sample, "Anular una fila que cambió", "/void", new { version = recordVersion + 1, reason = "Cancelado" });
        await WorkflowPostAsync(sample, "Anular sin motivo", "/void", new { version = recordVersion, reason = "" });
        await WorkflowPostAsync(sample, "Anular con un motivo demasiado largo", "/void", new { version = recordVersion, reason = new string('a', 501) });
    }

    private async Task RecordInactiveWorkflowAsync(WorkflowExample sample, Guid version, uint recordVersion, Guid question, string state)
    {
        await WorkflowGetAsync(sample, $"Preparar corrección de una respuesta {state}", "/correction");
        await WorkflowGetAsync(sample, $"Opciones para corregir una respuesta {state}", CorrectionsOptions, OptionsUrl(question));
        await CorrectionExampleAsync(sample, $"Corregir una respuesta {state}", version, recordVersion);
        await WorkflowPostAsync(sample, $"Anular una respuesta {state}", "/void", new { version = recordVersion, reason = "Cancelado" });
    }

    private async Task RecordCorrectionUploadErrorsAsync(IServiceProvider services, Guid tenantId, Guid ownerId, WorkflowExample sample,
        Guid version)
    {
        foreach (var own in new[] { true, false })
        {
            var target = sample with { Own = own };
            using (var large = new MultipartFormDataContent())
            {
                large.Headers.ContentLength = FormsEntryUploadSlotAttribute.MaxMultipartBytes + 1;
                await SendCorrectionExampleAsync(target, "Corrección con un cuerpo demasiado grande", large);
            }
            await using (var busy = await services.GetRequiredService<IExclusiveSlots>().TryTakeAsync(FormsEntryUploadSlotAttribute.Scope, ownerId, Ct))
            {
                Assert.NotNull(busy);
                await CorrectionExampleAsync(target, "Corregir mientras hay otro envío propio", version, 1);
            }
            using (var full = await services.GetRequiredService<FormsEntryUploadQueue>().TryAcquireAsync(tenantId, Ct))
            {
                Assert.NotNull(full);
                await CorrectionExampleAsync(target, "Corregir con la cola de envíos llena", version, 1);
            }
            try
            {
                _client.DefaultRequestHeaders.Add(EntryExampleUploadTimeout.RequestHeader, "1");
                await CorrectionExampleAsync(target, "Corrección cuyo cuerpo no llegó en plazo", version, 1);
            }
            finally
            {
                _client.DefaultRequestHeaders.Remove(EntryExampleUploadTimeout.RequestHeader);
            }
        }
    }

    private async Task RecordActionRetryExamplesAsync(IServiceProvider services, Guid tenantId, Guid ownerId, Guid form, Guid version)
    {
        const string Address = "avisos@example.test";
        var record = await AddExampleRecordAsync(services, tenantId, ownerId, form, version);
        var revision = FormRuleSet.Seal(form, 1, [new(FormRuleEvent.Received, [], [new(FormRuleActionKind.BuildPdf),
            new(FormRuleActionKind.SendEmail) { Text = "Tu respuesta está lista.", EmailRecipient = new(FormEmailRecipientKind.Address, null, null, Address, null) }])],
            ownerId, FirstRecordUtc);
        var rule = Assert.Single(revision.ReadRules());
        var pdf = FormActionExecution.Create(form, record.Id, revision.Id, rule, rule.Actions[0], 0, FirstRecordUtc, null);
        var send = FormActionExecution.Create(form, record.Id, revision.Id, rule, rule.Actions[1], 1, FirstRecordUtc, null);
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        using var tenant = provider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = provider.GetRequiredService<ApplicationDbContext>();
        var protectedAddress = provider.GetRequiredService<IPayloadProtector>().Protect(Address);
        var recipient = FormActionRecipient.Create(send.Id, FormActionRecipientKind.Address, FormActionRecipientChannel.Email, null, null, protectedAddress);
        await provider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            (await db.Set<FormRecord>().SingleAsync(item => item.Id == record.Id, ct)).SealRules(revision.Id);
            pdf.MarkUncertain();
            send.Complete();
            db.AddRange(revision, pdf, send, recipient);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        var sample = new WorkflowExample(form, record.Id, Own: false);
        var pdfPath = $"/executions/{pdf.Id:D}/retry";
        var addressPath = $"/executions/{send.Id:D}/recipients/{recipient.Id:D}/retry";
        await WorkflowGetAsync(sample, "Actividad con PDF en duda y aviso pendiente", "/workflow");
        await WorkflowGetAsync(sample with { RecordId = Guid.NewGuid() }, "Actividad de una respuesta que no existe", "/workflow");
        var invalidCursor = await WorkflowGetAsync(sample, "Cursor de entregas inválido", "/workflow", "/workflow?deliveryAfter=%2B");
        Assert.Equal("Validation.Failed", invalidCursor.GetProperty("code").GetString());
        var invalidLimit = await WorkflowGetAsync(sample, "Formato inválido del límite de entregas", "/workflow", "/workflow?deliveryLimit=invalido");
        Assert.Equal("Request.Invalid", invalidLimit.GetProperty("code").GetString());
        await WorkflowPostAsync(sample, "Reintentar una acción con versión inválida", ExecutionRetry, new { version = "inválida" }, pdfPath);
        await WorkflowPostAsync(sample, "Reintentar una acción que no existe", ExecutionRetry, new { version = pdf.Version }, $"/executions/{Guid.NewGuid():D}/retry");
        await WorkflowPostAsync(sample, "Reintentar una acción que ya terminó", ExecutionRetry, new { version = send.Version }, $"/executions/{send.Id:D}/retry");
        await WorkflowPostAsync(sample, "Reintentar una acción en duda", ExecutionRetry, new { version = pdf.Version }, pdfPath);
        await WorkflowPostAsync(sample, "Reintentar una acción cuya fila cambió", ExecutionRetry, new { version = pdf.Version }, pdfPath);

        await WorkflowPostAsync(sample, "Reintentar un aviso con versión inválida", RecipientRetry, new { version = "inválida" }, addressPath);
        await WorkflowPostAsync(sample, "Reintentar un aviso que no existe", RecipientRetry, new { version = recipient.Version },
            $"/executions/{send.Id:D}/recipients/{Guid.NewGuid():D}/retry");
        await WorkflowPostAsync(sample, "Reintentar un aviso todavía pendiente", RecipientRetry, new { version = recipient.Version }, addressPath);
        await provider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            recipient.UpdateDelivery(FormActionRecipientState.Unconfirmed);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        await WorkflowPostAsync(sample, "Reintentar un correo sin confirmar", RecipientRetry, new { version = recipient.Version }, addressPath);
        await WorkflowPostAsync(sample, "Reintentar un aviso cuya fila cambió", RecipientRetry, new { version = recipient.Version }, addressPath);

        var firstPage = await WorkflowGetAsync(sample, "Primer reintento en el historial de entregas", "/workflow", "/workflow?deliveryLimit=1");
        var history = firstPage.GetProperty("deliveryHistory");
        Assert.True(history.GetProperty("hasMore").GetBoolean());
        var cursor = history.GetProperty("nextCursor").GetString();
        Assert.NotNull(cursor);
        var nextPage = await WorkflowGetAsync(sample, "Siguiente reintento en el historial de entregas", "/workflow",
            $"/workflow?deliveryLimit=1&deliveryAfter={Uri.EscapeDataString(cursor)}");
        Assert.False(nextPage.GetProperty("deliveryHistory").GetProperty("hasMore").GetBoolean());
    }

    private static async Task<FormRecord> AddExampleRecordAsync(IServiceProvider services, Guid tenantId, Guid ownerId, Guid form,
        Guid version, bool approved = false)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        using var tenant = provider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = provider.GetRequiredService<ApplicationDbContext>();
        var record = await provider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var state = await db.Set<FormDefinitionState>().SingleAsync(item => item.DefinitionId == form, ct);
            var value = FormRecord.CreateMember(form, version, state.IssueNextNumber(), $"web:{ownerId:N}:{Guid.NewGuid():N}", "web",
                ownerId, [], FirstRecordUtc, FirstRecordUtc);
            if (approved)
            {
                value.RequestApproval();
                value.ResolveApproval(approved: true);
                var task = FormApprovalTask.Create(form, value.Id, Guid.NewGuid(), FirstRecordUtc, false, true);
                task.RecordDecision(true, null, ownerId, FirstRecordUtc.AddMinutes(1));
                db.Add(task);
            }
            db.Add(value);
            return Result<FormRecord>.Success(value);
        }, CommitPolicy.OnSuccess, Ct);
        return record.Value;
    }

    private Task<JsonElement> WorkflowGetAsync(WorkflowExample sample, string name, string suffix, string? actualSuffix = null) =>
        GetAsync(sample.Name(name), sample.Path + suffix, sample.Url + (actualSuffix ?? suffix));

    private Task<JsonElement> WorkflowPostAsync(WorkflowExample sample, string name, string suffix, object body, string? actualSuffix = null) =>
        PostAsync(sample.Name(name), sample.Path + suffix, sample.Url + (actualSuffix ?? suffix), body, idempotent: true);

    private async Task<JsonElement> CorrectionExampleAsync(WorkflowExample sample, string name, Guid version, uint recordVersion,
        object[]? answers = null, string reason = "Completar la nota del pedido", bool malformedVersion = false)
    {
        using var body = new MultipartFormDataContent
        {
            { new StringContent(malformedVersion ? "no-es-un-id" : version.ToString("D")), "versionId" },
            { new StringContent(recordVersion.ToString(CultureInfo.InvariantCulture)), "version" },
            { new StringContent(JsonSerializer.Serialize(answers ?? [])), "answers" },
            { new StringContent(reason), "reason" },
        };
        return await SendCorrectionExampleAsync(sample, name, body);
    }

    private async Task<JsonElement> SendCorrectionExampleAsync(WorkflowExample sample, string name, MultipartFormDataContent body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, sample.Url + "/corrections") { Content = body };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var response = await _client.SendAsync(request, Ct);
        return await _recorder.RecordAsync(sample.Name(name), "POST", sample.Path + "/corrections", response, Ct);
    }

    private static string OptionsUrl(Guid question) => $"/correction/questions/{question:D}/options";

    private sealed record WorkflowExample(Guid FormId, Guid RecordId, bool Own)
    {
        private string Segment => Own ? "own-records" : "records";
        internal string Path => $"{EntryForm}/{Segment}/{{recordId}}";
        internal string Url => $"{EntryForms}/{FormId:D}/{Segment}/{RecordId:D}";
        internal string Name(string name) => $"{name} ({(Own ? "lo propio" : "organización")})";
    }
}
