using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Services.Legal;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Legal;

/// <summary>Comprueba la preparación real y el retiro en PostgreSQL sin enviar correos ni activar el transporte externo.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class DataExportProcessingTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Exhaustion_closes_only_a_pending_request_and_allows_a_fresh_one(bool interrupted)
    {
        await using var host = DataExportTests.ManualHost(factory);
        using var client = DataExportTests.CreateClient(host);
        await AccountJourney.RegisterAsync(factory, client, Ct);
        var id = await DataExportTests.RequestAsync(client);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (interrupted)
            Assert.NotNull((await services.GetRequiredService<IDataExportPreparationService>().ClaimAsync(id, Ct)).Value);

        var message = new PrepareDataExport(id);
        var worker = services.GetRequiredService<IQueuedMessageConsumer<PrepareDataExport>>();
        await worker.GiveUpAsync(message, Ct);
        await worker.GiveUpAsync(message, Ct);
        await ConsumeAsync(host, message);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var export = await db.DataExports.AsNoTracking().SingleAsync(item => item.Id == id, Ct);
        Assert.Equal(DataExportState.Failed, export.State);
        Assert.Null(export.FileId);
        Assert.Null(export.ReadyAtUtc);
        Assert.Equal(DataExportErrors.Failed, export.DownloadError(export.RequestedAtUtc));
        Assert.NotEqual(id, await DataExportTests.RequestAsync(client));
    }

    [Fact]
    public async Task Two_consumers_publish_one_private_json_and_one_link_for_both_accesses()
    {
        await using var host = DataExportTests.ManualHost(factory);
        using var client = DataExportTests.CreateClient(host);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        using var other = DataExportTests.CreateClient(host);
        var stranger = await AccountJourney.RegisterAsync(factory, other, Ct);
        var company = await OrganizationJourney.StageAsync(factory, owner, "Mi organización de prueba", Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, company);
        var id = await DataExportTests.RequestAsync(client);
        var download = $"/api/me/data-export/{id}/download";
        using var pending = await client.GetAsync(download, Ct);
        Assert.Equal(HttpStatusCode.Conflict, pending.StatusCode);
        // El primer consumidor cayó tras pasar a Processing. Solo quedan las entregas de la cola.
        await using (var abandoned = host.Services.CreateAsyncScope())
            Assert.NotNull((await abandoned.ServiceProvider.GetRequiredService<IDataExportPreparationService>().ClaimAsync(id, Ct)).Value);
        await Task.WhenAll(ConsumeAsync(host, new PrepareDataExport(id)), ConsumeAsync(host, new PrepareDataExport(id)));
        await ConsumeAsync(host, new PrepareDataExport(id));
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<PrepareDataExport>>().GiveUpAsync(new PrepareDataExport(id), Ct);
        var export = await db.DataExports.AsNoTracking().SingleAsync(item => item.Id == id, Ct);
        Assert.Equal(DataExportState.Ready, export.State);
        Assert.Equal(export.ReadyAtUtc!.Value.AddHours(48), export.ExpiresAtUtc);
        Assert.NotNull(export.FileId);
        Assert.True(await db.Set<ArquitecturaBaseMultitenant.Domain.Files.PlatformStoredFile>().AsNoTracking().AnyAsync(file => file.Id == export.FileId, Ct));
        var protector = scope.ServiceProvider.GetRequiredService<IPayloadProtector>();
        var notices = await db.OutboxMessages.AsNoTracking().Where(item => item.UserId == owner.UserId
            && item.Channel == OutboxChannel.Email && item.DiscardAfterUtc == export.ExpiresAtUtc)
            .Select(item => item.EncryptedPayload).ToArrayAsync(Ct);
        var mail = JsonSerializer.Deserialize<EmailMessage>(protector.Unprotect(Assert.Single(notices)))!;
        Assert.Equal(owner.Email.Value, mail.To);
        Assert.Contains($"/cuenta?dataExport={id:D}", mail.HtmlBody, StringComparison.Ordinal);
        using var denied = await other.GetAsync(download, Ct);
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);
        var first = await ReadFileAsync(client, download);
        Assert.Contains(owner.Email.Value, first, StringComparison.Ordinal);
        Assert.DoesNotContain(stranger.Email.Value, first, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(first);
        Assert.Equal(1, json.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(owner.Email.Value, json.RootElement.GetProperty("account").GetProperty("contacts")[0].GetProperty("value").GetString());
        Assert.True(json.RootElement.TryGetProperty("personal", out _));
        Assert.Contains(json.RootElement.GetProperty("organizations").EnumerateArray(),
            item => item.GetProperty("name").GetString() == "Mi organización de prueba");
        await AccountJourney.AuthorizeAsync(client, "consumer", Ct);
        Assert.Equal(first, await ReadFileAsync(client, download));
    }

    [Fact]
    public async Task A_deletion_between_sources_stops_generation_without_publication_or_retry()
    {
        await using var host = DataExportTests.ManualHost(factory);
        using var client = DataExportTests.CreateClient(host);
        await AccountJourney.RegisterAsync(factory, client, Ct);
        var id = await DataExportTests.RequestAsync(client);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var sources = services.GetServices<IAccountDataExportSource>().ToArray();
        var writer = new DataExportWriter(
            [sources[0], new RequestDeletion(client), sources[0]], services.GetRequiredService<TimeProvider>());
        var worker = ActivatorUtilities.CreateInstance<DataExportProcessingService>(
            services, writer);
        var result = await worker.ConsumeAsync(new PrepareDataExport(id), Ct);
        Assert.True(result.IsSuccess);
        var export = await services.GetRequiredService<ApplicationDbContext>().DataExports.AsNoTracking().SingleAsync(item => item.Id == id, Ct);
        Assert.Equal(DataExportState.Revoked, export.State);
        Assert.Null(export.FileId);
    }

    private sealed class RequestDeletion(HttpClient client) : IAccountDataExportSource
    {
        public async Task WriteAsync(Guid userId, Utf8JsonWriter writer, CancellationToken ct)
        {
            using var response = await AccountJourney.PostAsync(client, "/api/me/deletion", new { reason = "Interrumpir" }, ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task A_storage_outage_is_reported_only_to_the_owner_and_can_be_retried()
    {
        await using var storage = factory.Services.CreateAsyncScope();
        var files = new UnavailableStorage(storage.ServiceProvider.GetRequiredService<IFileStore>());
        await using var host = DataExportTests.ManualHost(factory, services =>
        {
            services.RemoveAll<IFileStore>();
            services.RemoveAll<IFileStoreMaintenance>();
            services.AddSingleton<IFileStore>(files);
            services.AddSingleton(storage.ServiceProvider.GetRequiredService<IFileStoreMaintenance>());
        });
        using var client = DataExportTests.CreateClient(host);
        await AccountJourney.RegisterAsync(factory, client, Ct);
        var id = await DataExportTests.RequestAsync(client);
        await ConsumeAsync(host, new PrepareDataExport(id));
        var path = $"/api/me/data-export/{id}/download";
        files.Unavailable = true;
        using var failed = await client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        using var problem = await failed.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal(DataExportErrors.StorageUnavailable.Code, problem!.RootElement.GetProperty("code").GetString());
        files.Unavailable = false;
        Assert.NotEmpty(await ReadFileAsync(client, path));
    }

    private sealed class UnavailableStorage(IFileStore inner) : IFileStore
    {
        public bool Unavailable { get; set; }

        public Task<StoredObject> PutAsync(FileObject file, Stream content, CancellationToken ct) =>
            inner.PutAsync(file, content, ct);

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct) =>
            Unavailable ? throw new IOException("Storage unavailable") : inner.OpenReadAsync(storageKey, ct);

        public Task DeleteAsync(string storageKey, CancellationToken ct) => inner.DeleteAsync(storageKey, ct);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Requesting_deletion_revokes_the_link_before_cleanup_even_if_the_worker_was_running(bool ready)
    {
        await using var host = DataExportTests.ManualHost(factory);
        using var client = DataExportTests.CreateClient(host);
        await AccountJourney.RegisterAsync(factory, client, Ct);
        var id = await DataExportTests.RequestAsync(client);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var preparation = services.GetRequiredService<IDataExportPreparationService>();
        DataExportClaim? claim = null;
        if (ready) await ConsumeAsync(host, new PrepareDataExport(id));
        else claim = (await preparation.ClaimAsync(id, Ct)).Value;
        using var deletion = await AccountJourney.PostAsync(client, "/api/me/deletion", new { reason = "Prueba de baja" }, Ct);
        Assert.Equal(HttpStatusCode.OK, deletion.StatusCode);
        if (!ready)
        {
            var file = new VerifiedFile(DataExportFile.Use, "unused", null, DataExportFile.Name, "application/json",
                2, new string('a', 64), null, null, null);
            Assert.False((await preparation.PublishAsync(claim!, file, Ct)).Value);
        }
        var db = services.GetRequiredService<ApplicationDbContext>();
        var revoked = await db.DataExports.AsNoTracking().SingleAsync(item => item.Id == id, Ct);
        Assert.Equal(DataExportState.Revoked, revoked.State);
        Assert.Equal(DataExportErrors.NotFound, revoked.DownloadError(revoked.RequestedAtUtc));
        await ConsumeAsync(host, new ExpireDataExport(id));
        await ConsumeAsync(host, new ExpireDataExport(id));
        Assert.False(await db.DataExports.AsNoTracking().AnyAsync(item => item.Id == id && item.FileId != null, Ct));
    }

    [Fact]
    public async Task Removing_the_last_email_while_preparing_fails_without_publishing()
    {
        await using var host = DataExportTests.ManualHost(factory);
        using var client = DataExportTests.CreateClient(host);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var id = await DataExportTests.RequestAsync(client);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var preparation = services.GetRequiredService<IDataExportPreparationService>();
        var claim = (await preparation.ClaimAsync(id, Ct)).Value!;
        var db = services.GetRequiredService<ApplicationDbContext>();
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            await db.LoginMethods.Where(item => item.UserId == owner.UserId).ExecuteDeleteAsync(token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        var file = new VerifiedFile(DataExportFile.Use, "unused", null, DataExportFile.Name, "application/json",
            2, new string('b', 64), null, null, null);
        Assert.False((await preparation.PublishAsync(claim, file, Ct)).Value);
        var failed = await db.DataExports.AsNoTracking().SingleAsync(item => item.Id == id, Ct);
        Assert.Equal(DataExportState.Failed, failed.State);
        Assert.Null(failed.FileId);
        using var response = await AccountJourney.PostAsync(client, "/api/me/data-export", new { confirmedEmail = owner.Email.Value }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal(DataExportErrors.EmailRequired.Code, problem!.RootElement.GetProperty("code").GetString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Confirmed_email_survives_a_primary_change_before_publication_or_dispatch(bool published)
    {
        await using var host = DataExportTests.ManualHost(factory);
        using var client = DataExportTests.CreateClient(host);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var (firstId, second) = await AddSecondEmailAsync(host, owner);
        var id = await DataExportTests.RequestAsync(client);
        var message = new PrepareDataExport(id);
        if (published) await ConsumeAsync(host, message);
        using var primary = await client.PutAsJsonAsync($"/api/me/login-methods/{second.Id:D}/primary", new { }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, primary.StatusCode);
        await ConsumeAsync(host, message);
        await ConsumeAsync(host, message);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var (notice, mail) = await ReadNoticeAsync(services, id);
        Assert.Equal(owner.Email.Value, mail.To);
        var guard = Assert.Single(services.GetServices<IEmailDispatchPolicy>(), item => item.Key == mail.DispatchPolicy);
        Assert.True(await guard.AllowsAsync(notice, null, mail.To, Ct));
        using var removed = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/me/login-methods/{firstId:D}")
        { Content = JsonContent.Create(new { }) }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.False(await guard.AllowsAsync(notice, null, mail.To, Ct));
        Assert.NotEqual(id, await DataExportTests.RequestAsync(client));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Removing_the_confirmed_email_requires_a_new_confirmation_even_if_another_is_valid(bool reconfirmBeforePublication)
    {
        await using var host = DataExportTests.ManualHost(factory);
        using var client = DataExportTests.CreateClient(host);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var (firstId, second) = await AddSecondEmailAsync(host, owner);
        var id = await DataExportTests.RequestAsync(client);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        Assert.NotNull((await services.GetRequiredService<IDataExportPreparationService>().ClaimAsync(id, Ct)).Value);
        using var removed = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/me/login-methods/{firstId:D}")
        { Content = JsonContent.Create(new { }) }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        if (!reconfirmBeforePublication)
        {
            await ConsumeAsync(host, new PrepareDataExport(id));
            var db = services.GetRequiredService<ApplicationDbContext>();
            var failed = await db.DataExports.AsNoTracking().SingleAsync(item => item.Id == id, Ct);
            Assert.Equal(DataExportState.Failed, failed.State);
            Assert.Null(failed.FileId);
        }
        var retry = await DataExportTests.RequestAsync(client, reconfirmBeforePublication ? "Processing" : "Queued");
        Assert.Equal(reconfirmBeforePublication, id == retry);
        await ConsumeAsync(host, new PrepareDataExport(id));
        await ConsumeAsync(host, new PrepareDataExport(retry));
        Assert.Equal(second.Value, (await ReadNoticeAsync(services, retry)).Mail.To);
    }

    private static async Task<(Guid FirstId, LoginMethod Second)> AddSecondEmailAsync(
        WebApplicationFactory<Program> host, AccountJourney owner)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var first = Assert.Single(await services.GetRequiredService<ILoginMethodReader>().ListByUserIdAsync(owner.UserId, Ct));
        var second = LoginMethod.CreateEmail(owner.UserId, Email.Create($"second-{owner.UserId:N}@example.test").Value);
        second.Verify(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
        {
            services.GetRequiredService<ILoginMethodRepository>().Add(second);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return (first.Id, second);
    }

    private static async Task<(Guid Notice, EmailMessage Mail)> ReadNoticeAsync(IServiceProvider services, Guid id)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var export = await db.DataExports.AsNoTracking().SingleAsync(item => item.Id == id, Ct);
        Assert.Equal(DataExportState.Ready, export.State);
        var notices = await db.OutboxMessages.AsNoTracking().Where(item => item.UserId == export.UserId
            && item.Channel == OutboxChannel.Email && item.DiscardAfterUtc == export.ExpiresAtUtc)
            .Select(item => new { item.Id, item.EncryptedPayload }).ToArrayAsync(Ct);
        var notice = Assert.Single(notices);
        var protector = services.GetRequiredService<IPayloadProtector>();
        var mail = JsonSerializer.Deserialize<EmailMessage>(protector.Unprotect(notice.EncryptedPayload))!;
        Assert.Contains($"/cuenta?dataExport={id:D}", mail.HtmlBody, StringComparison.Ordinal);
        return (notice.Id, mail);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Stale_confirmation_does_not_create_an_export_or_redirect_a_pending_one(bool pending)
    {
        await using var host = DataExportTests.ManualHost(factory);
        using var client = DataExportTests.CreateClient(host);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var (_, second) = await AddSecondEmailAsync(host, owner);
        if (pending) await DataExportTests.RequestAsync(client);
        using var primary = await client.PutAsJsonAsync($"/api/me/login-methods/{second.Id:D}/primary", new { }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, primary.StatusCode);
        using var response = await AccountJourney.PostAsync(client, "/api/me/data-export",
            new { confirmedEmail = pending ? second.Value : owner.Email.Value }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal("Identity.DataExport.EmailChanged", problem!.RootElement.GetProperty("code").GetString());
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(pending ? 1 : 0, await db.DataExports.CountAsync(item => item.UserId == owner.UserId, Ct));
    }

    private static async Task ConsumeAsync<T>(WebApplicationFactory<Program> host, T message) where T : class, IQueuedMessage
    {
        await using var scope = host.Services.CreateAsyncScope();
        var consumer = scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<T>>();
        var result = await consumer.ConsumeAsync(message, Ct);
        Assert.True(result.IsSuccess, result.Error.Code);
    }

    private static async Task<string> ReadFileAsync(HttpClient client, string download)
    {
        using var response = await client.GetAsync(download, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("application/json", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("mis-datos.json", response.Content.Headers.ContentDisposition!.FileNameStar);
        return await response.Content.ReadAsStringAsync(Ct);
    }
}
