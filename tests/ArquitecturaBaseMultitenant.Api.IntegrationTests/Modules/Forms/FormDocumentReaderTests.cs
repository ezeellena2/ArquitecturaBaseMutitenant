using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Quotas;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ManualJobsGroup.Name)]
public sealed class FormDocumentReaderTests(ManualJobsFixture fixture)
{
    private static readonly DateTime Now = new(2026, 12, 12, 15, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Reading_and_search_only_include_documents_in_the_current_organization()
    {
        var ct = TestContext.Current.CancellationToken;
        const string searchText = "8.700,30 8700,30 27343456704 OP-82";
        var foreign = await SeedAsync("Consulta externa", searchText, 2, ct);
        var owned = await SeedAsync("Consulta propia", searchText, 3, ct);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(owned.TenantId, TenantKind.Business);
        var reader = scope.ServiceProvider.GetRequiredService<IFormDocumentReader>();
        foreach (var value in new[] { "8.700,30", "8700,30", "27343456704", "op-82" })
        {
            var query = new FormDocumentQuery(new FormDocumentSearchRequest { Search = value }, [], [], null, null, [], false, false);
            var page = await reader.SearchAsync(query, ct);
            Assert.Equal(3, page.TotalCount);
            Assert.Equal(owned.DocumentIds.Order(), page.Items.Select(row => row.Id).Order());
            Assert.Equal(page.TotalCount, (await reader.CountAsync(query, ct)).Total);
        }

        var ownDocument = Assert.Single(owned.DocumentIds.Take(1));
        Assert.Equal(ownDocument, (await reader.FindAsync(ownDocument, false, ct))?.Row.Id);
        Assert.Null(await reader.FindAsync(foreign.DocumentIds[0], false, ct));
        Assert.Null(await reader.FindFileIdAsync(foreign.DocumentIds[0], ct));
        Assert.Null(await reader.FindSimilarAsync(4, Now, ct));
        var similar = Assert.IsType<FormDocumentPendingRow>(await reader.FindSimilarAsync(3, Now, ct));
        Assert.Equal(3, similar.Count);
        Assert.Contains(similar.DocumentId!.Value, owned.DocumentIds);
    }

    [Theory]
    [InlineData("state", false)]
    [InlineData("-state", true)]
    public async Task State_sorts_by_the_review_workflow(string sort, bool descending)
    {
        var ct = TestContext.Current.CancellationToken;
        var own = await SeedAsync("Documentos por estado", "prueba", 3, ct, variedStates: true);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(own.TenantId, TenantKind.Business);
        var reader = scope.ServiceProvider.GetRequiredService<IFormDocumentReader>();
        var query = new FormDocumentQuery(new FormDocumentSearchRequest { Sort = sort }, [], [], null, null, [], false, false);

        var page = await reader.SearchAsync(query, ct);
        var expected = descending ? own.DocumentIds.Reverse() : own.DocumentIds;
        Assert.Equal(expected, page.Items.Select(row => row.Id));
    }

    [Fact]
    public async Task Action_lookup_applies_organization_scope_and_rejects_ambiguous_encrypted_names()
    {
        var ct = TestContext.Current.CancellationToken;
        var foreign = await SeedAsync("Otro archivo", "prueba", 1, ct);
        var own = await SeedAsync("Archivo propio", "prueba", 1, ct);
        var duplicates = await SeedAsync("Archivos con el mismo nombre", "prueba", 2, ct);
        // Sin persona en la petición, la bandeja real no deja atender ninguna: acá se prueba el alcance, no la bandeja.
        await using var host = fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.RemoveAll<IStructuredInboxAccess>().AddSingleton<IStructuredInboxAccess>(new EveryInbox())));
        await using var scope = host.Services.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>();
        var reader = scope.ServiceProvider.GetRequiredService<IFormDocumentActionReader>();

        using (tenant.Enter(own.TenantId, TenantKind.Business))
        {
            Assert.Equal(own.DocumentIds[0], (await reader.FindNamedAsync("ARCHIVO.pdf", record: false, ct))?.Id);
            Assert.Null(await reader.FindNamedAsync("archivo.pdf", record: true, ct));
            Assert.Null(await reader.FindAsync(foreign.DocumentIds[0], record: false, ct));
        }
        using (tenant.Enter(duplicates.TenantId, TenantKind.Business))
            Assert.Null(await reader.FindNamedAsync("archivo.pdf", record: false, ct));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_expired_read_refunds_the_reservation_while_reaching_the_pdf_limit_counts_as_an_attempt(bool limitExceeded)
    {
        var ct = TestContext.Current.CancellationToken;
        var own = await SeedAsync("Lectura acotada", "prueba", 1, ct, variedStates: true);
        var id = Assert.Single(own.DocumentIds);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(own.TenantId, TenantKind.Business);
        var state = services.GetRequiredService<IFormDocumentReadStateService>();
        var sender = StructuredRecipient.Contact(Guid.NewGuid());
        Assert.True((await state.BeginAsync(id, sender, "UTC", ct)).Value);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var documents = db.Set<FormDocument>().AsNoTracking();
        var reserved = await documents.SingleAsync(item => item.Id == id, ct);
        var keys = JsonSerializer.Deserialize<WindowQuotaKey[]>(reserved.ReadQuotaKeysJson!, JsonSerializerOptions.Web);
        Assert.NotNull(keys);
        Assert.Equal(2, keys.Length);

        var reason = limitExceeded ? FormDocumentUnreadReason.Unreadable : (FormDocumentUnreadReason?)null;
        Assert.True((await state.StopAsync(id, reason, true, null, null, limitExceeded, ct)).IsSuccess);
        var stopped = await documents.SingleAsync(item => item.Id == id, ct);
        Assert.Equal(reason, stopped.UnreadReason);
        Assert.Null(stopped.ReadProviderAttemptedAtUtc);

        var expiresUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddDays(1);
        var buckets = keys.Select(key => new WindowQuotaBucket(key, expiresUtc, 1)).ToArray();
        var counter = services.GetRequiredService<IWindowQuotaCounter>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var retried = await unitOfWork.ExecuteInTransactionAsync(async token =>
            Result.Success(await counter.TryReserveAsync(buckets, 1, token)), CommitPolicy.OnSuccess, ct);
        Assert.Equal(!limitExceeded, retried.Value.Admitted);
    }

    [Fact]
    public async Task A_choice_is_sealed_with_reachable_options_and_a_replayed_read_emits_one_message()
    {
        var ct = TestContext.Current.CancellationToken;
        var own = await SeedAsync("Lectura ambigua", "prueba", 1, ct, variedStates: true);
        var id = Assert.Single(own.DocumentIds);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(own.TenantId, TenantKind.Business);
        var documents = services.GetRequiredService<ApplicationDbContext>().Set<FormDocument>().AsNoTracking();
        var original = await documents.SingleAsync(row => row.Id == id, ct);
        var sink = services.GetRequiredService<IStructuredDocumentSink>();
        Assert.True(await sink.HasReceiptAsync(original.SourceMessageId, ct));
        Assert.False(await sink.HasReceiptAsync(Guid.NewGuid(), ct));
        var reply = new CapturedDocumentReply();
        var clock = services.GetRequiredService<TimeProvider>();
        var state = new FormDocumentReadStateService(services.GetRequiredService<FormDocumentReadingWriter>(), reply,
            services.GetRequiredService<FormDocumentTopicWriter>(), services.GetRequiredService<IUnitOfWork>(), clock,
            NullLogger<FormDocumentReadStateService>.Instance);
        var sender = StructuredRecipient.Member(original.SenderUserId!.Value);
        var origin = new StructuredDocumentOrigin(Guid.NewGuid(), original.ConversationId, original.SourceMessageId, original.FileId, null, sender);
        var first = Candidate("Pago", false);
        var second = Candidate("Recibo web", true);
        var available = new[] { first, second };
        var job = new ReadFormDocument(own.TenantId, id, origin.ChannelId);
        var classification = new StructuredDocumentClassification([first.Model.DefinitionId, second.Model.DefinitionId], "Lectura", "Pago");
        Assert.True((await state.BeginAsync(id, sender, "UTC", ct, origin)).Value);
        for (var delivery = 0; delivery < 2; delivery++)
            Assert.True((await state.SaveClassificationAsync(job, new string('a', 64), classification, available, ct, origin)).IsSuccess);

        var stored = await documents.SingleAsync(row => row.Id == id, ct);
        Assert.Equal(FormDocumentState.Unclassified, stored.State);
        Assert.Null(stored.ExtractionOperationId);
        Assert.NotNull(stored.DeleteAtUtc);
        Assert.Equal([first.Model.DefinitionId], Assert.IsType<Guid[]>(stored.CandidateDefinitionIds));
        var sealedRead = FormDocumentReadingWriter.ReadClassification(stored.Read);
        Assert.Equal(first.Model.VersionId, sealedRead!.ChoiceVersions![first.Model.DefinitionId]);
        var message = Assert.Single(reply.Messages);
        Assert.Equal(StructuredDocumentMessageKind.ChooseRecognition, message.Kind);
        Assert.Equal("Pago", Assert.Single(message.Choices!));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Expired_document_work_closes_only_the_interrupted_step(bool extract)
    {
        var ct = TestContext.Current.CancellationToken;
        var own = await SeedAsync("Lectura interrumpida", "prueba", 1, ct, variedStates: true);
        var id = Assert.Single(own.DocumentIds);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(own.TenantId, TenantKind.Business);
        var state = services.GetRequiredService<IFormDocumentReadStateService>();
        var documents = services.GetRequiredService<ApplicationDbContext>().Set<FormDocument>().AsNoTracking();
        var read = new ReadFormDocument(own.TenantId, id, Guid.NewGuid());
        Assert.True((await state.BeginAsync(id, StructuredRecipient.Contact(Guid.NewGuid()), "UTC", ct)).Value);
        Assert.True((await state.MarkProviderAttemptAsync(id, ct)).Value);
        if (extract)
        {
            var definition = FormDefinition.Create("Pago", "PAG", FormAudience.Both, "Enviar",
                [new(null, FormQuestionType.ShortText, "Cliente", null, false, 80, null, null, null, null, null, [])], []).Value;
            var version = FormVersion.Seal(definition, 1, Guid.NewGuid(), Now).Value;
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ApplicationDbContext>().AddRange(definition, version);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, ct)).IsSuccess);
            var candidate = new FormDocumentCandidate(new(definition.Id, version.Id, "Pago", "Pago", []),
                new("Pago", false, [], [], null), false, false);
            var classification = new StructuredDocumentClassification([candidate.Model.DefinitionId], "Lectura", "Pago");
            Assert.True((await state.SaveClassificationAsync(read, new string('b', 64), classification, [candidate], ct)).IsSuccess);
            var current = await documents.SingleAsync(row => row.Id == id, ct);
            var operation = Assert.IsType<Guid>(current.ExtractionOperationId);
            await CloseAsync(read);
            await CloseAsync(new ExtractFormDocument(own.TenantId, id, read.ChannelId, Guid.NewGuid()));
            Assert.Equal(operation, (await documents.SingleAsync(row => row.Id == id, ct)).ExtractionOperationId);
            await CloseAsync(new ExtractFormDocument(own.TenantId, id, read.ChannelId, operation));
        }
        else await CloseAsync(read);
        var stopped = await documents.SingleAsync(row => row.Id == id, ct);
        Assert.Equal(FormDocumentState.Unclassified, stopped.State);
        Assert.Equal(FormDocumentUnreadReason.Unreadable, stopped.UnreadReason);
        Assert.Null(stopped.ExtractionOperationId);

        Task CloseAsync<T>(T message) where T : class, IQueuedMessage =>
            ExpiredDispatch.DeliverAsync(fixture.Factory, fixture.Factory.Services, message, ct, exhausted: true);
    }

    private static FormDocumentCandidate Candidate(string name, bool appOnly) => new(
        new(Guid.NewGuid(), Guid.NewGuid(), name, name, []), new(name, false, [], [], null), appOnly, false);

    private sealed class EveryInbox : IStructuredInboxAccess
    {
        public Task<bool> CanAttendAsync(StructuredConversationInbox inbox, CancellationToken ct) => Task.FromResult(true);
    }

    private sealed class CapturedDocumentReply : IStructuredDocumentConversation, IStructuredDocumentReply
    {
        internal List<StructuredDocumentMessage> Messages { get; } = [];
        public Task<IStructuredDocumentReply?> LockReplyAsync(StructuredDocumentOrigin origin, CancellationToken ct) =>
            Task.FromResult<IStructuredDocumentReply?>(this);

        public Task SendAsync(StructuredDocumentMessage message, CancellationToken ct)
        {
            Messages.Add(message);
            return Task.CompletedTask;
        }
    }

    private async Task<(Guid TenantId, Guid[] DocumentIds)> SeedAsync(string name, string searchText, int count, CancellationToken ct,
        bool variedStates = false)
    {
        var organization = Tenant.CreateBusiness(name, requiresApproval: false);
        Assert.True(organization.Activate().IsSuccess);
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(organization.Id, TenantKind.Business);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var files = services.GetRequiredService<StoredFileWriter>();
        var repository = services.GetRequiredService<IFormDocumentRepository>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var fileIds = new List<Guid>();
        await unitOfWork.ExecuteInTransactionAsync(_ =>
        {
            db.Tenants.Add(organization);
            for (var index = 0; index < count; index++)
            {
                var file = files.Add(new VerifiedFile("whatsapp:chat", Guid.NewGuid().ToString("N"), null, "archivo.pdf",
                    FileMediaTypes.Pdf, 640, new string('a', 64), null, null, organization.Id));
                fileIds.Add(file.Id);
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, ct);

        var documentIds = new List<Guid>();
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            for (var index = 0; index < fileIds.Count; index++)
            {
                var received = Now.AddMinutes(index);
                var fileId = fileIds[index];
                var document = FormDocument.Receive(fileId, Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Internal, Guid.NewGuid(), null, received);
                if (!variedStates || index > 0)
                {
                    Assert.True(document.BeginRead("[]", received));
                    Assert.True(document.FinishClassified(new string('a', 64), "{}", [], null, received, searchText, new string('1', 64)));
                }
                if (variedStates && index > 1) Assert.True(document.Discard(received).IsSuccess);
                repository.Add(document);
                Assert.True(await files.TryRetainAsync(fileId, FormDocument.FileUse, document.Id, token));
                documentIds.Add(document.Id);
            }
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
        return (organization.Id, [.. documentIds]);
    }
}
