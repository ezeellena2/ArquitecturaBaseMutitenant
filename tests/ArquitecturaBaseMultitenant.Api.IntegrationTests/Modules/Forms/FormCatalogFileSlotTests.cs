using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.Uploads;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// La barrera en las dos rutas multipart de los catálogos (C11), con <c>FormCatalogFileSlotAttribute</c>: con la de la persona
/// tomada, la vista previa y aplicar responden 409 Busy antes de la idempotencia, que lee el formulario para su huella, así que no
/// se lee el archivo; con su organización sin lugar, 429 TooManyAtOnce con <c>Retry-After</c>; y el pedido que pasa la suelta al
/// terminar.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormCatalogFileSlotTests(ApiFactory factory)
{
    private const string Catalogs = "/api/organization/forms/catalogs/";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Both_multipart_routes_use_the_sealed_spreadsheet_for_its_catalog_and_record_the_import(bool hasHeader)
    {
        var lookup = new SpreadsheetProposalLookup(hasHeader);
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IAssistantProposalLookup>();
            services.AddSingleton<IAssistantProposalLookup>(lookup);
        }));
        var (client, tenantId, userId) = await BusinessAsync(host);
        using var http = client;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Origen", ("A", "Uno"));
        var unrelated = await FormsTestData.CreateManualAsync(factory, tenantId, "Otro catálogo", ("A", "Otro"));
        var proposal = new StructuredAuthoringProposal(Guid.NewGuid(), Guid.NewGuid(), userId, DateTime.UnixEpoch,
            StructuredAuthoringChannel.Home, StructuredAuthoringKind.CatalogImport, default, default, catalog.Id)
        {
            Spreadsheet = new StructuredAuthoringSpreadsheet(userId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
            SpreadsheetColumns = new Dictionary<string, int> { ["code"] = 2, ["text"] = 1 },
            SpreadsheetHasHeaderRow = hasHeader,
        };
        lookup.Proposal = proposal;

        using (var wrongSource = ProposalForm(proposal, unrelated.Version))
        using (var response = await client.PostAsync($"{Catalogs}{unrelated.Id:D}/imports/previews", wrongSource, Ct))
            (await AssertProblemAsync(response, HttpStatusCode.NotFound, FormProposalErrors.NotFoundCode)).Dispose();
        Assert.Equal(0, lookup.Reads);

        using (var mixed = ProposalForm(proposal, catalog.Version))
        {
            mixed.Add(new ByteArrayContent("code,text\nA,Reemplazo\n"u8.ToArray()), "file", "opciones.csv");
            using var response = await client.PostAsync($"{Catalogs}{catalog.Id:D}/imports/previews", mixed, Ct);
            (await AssertProblemAsync(response, HttpStatusCode.BadRequest, ValidationError.ErrorCode)).Dispose();
        }
        Assert.Equal(0, lookup.Reads);

        using var previewForm = ProposalForm(proposal, catalog.Version);
        using var preview = await client.PostAsync($"{Catalogs}{catalog.Id:D}/imports/previews", previewForm, Ct);
        preview.EnsureSuccessStatusCode();
        using var inspected = JsonDocument.Parse(await preview.Content.ReadAsStringAsync(Ct));
        var changed = Assert.Single(inspected.RootElement.GetProperty("changed").GetProperty("items").EnumerateArray());
        Assert.Equal("A", changed.GetProperty("code").GetString());
        Assert.Equal("Dos", changed.GetProperty("after").GetString());
        using var applyForm = ProposalForm(proposal, catalog.Version);
        applyForm.Add(new StringContent(inspected.RootElement.GetProperty("sha256").GetString()!), "sha256");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Catalogs}{catalog.Id:D}/imports") { Content = applyForm };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var apply = await client.SendAsync(request, Ct);
        apply.EnsureSuccessStatusCode();
        Assert.Equal(2, lookup.Reads);
        Assert.Equal(1, lookup.Locks);

        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var outcomes = scope.ServiceProvider.GetRequiredService<IFormAuthoringOutcomeRepository>();
        var saved = await outcomes.FindAsync(proposal.Id, proposal.TurnId, userId, Ct);
        Assert.NotNull(saved);
        Assert.Equal(FormAuthoringKind.CatalogImport, saved.Kind);
        Assert.Equal(catalog.Id, saved.CreatedId);
    }

    private static MultipartFormDataContent ProposalForm(StructuredAuthoringProposal proposal, uint version) => new()
    {
        { new StringContent(proposal.TurnId.ToString("D")), "source.turnId" },
        { new StringContent(proposal.Id.ToString("D")), "source.proposalId" },
        { new StringContent("Replace"), "mode" },
        { new StringContent(version.ToString(System.Globalization.CultureInfo.InvariantCulture)), "version" },
    };

    private sealed class SpreadsheetProposalLookup(bool hasHeader) : IAssistantProposalLookup
    {
        internal StructuredAuthoringProposal? Proposal { get; set; }
        internal int Reads { get; private set; }
        internal int Locks { get; private set; }

        public Task<Result<StructuredAuthoringProposal>> FindAsync(Guid turnId, Guid proposalId, CancellationToken ct) =>
            Task.FromResult<Result<StructuredAuthoringProposal>>(Proposal is { } proposal && proposal.TurnId == turnId && proposal.Id == proposalId
                ? proposal : AssistantErrors.ProposalNotFound);

        public Task<Result<StructuredAuthoringProposal>> LockAsync(Guid turnId, Guid proposalId, CancellationToken ct)
        {
            Locks++;
            return FindAsync(turnId, proposalId, ct);
        }

        public Task<Result<StructuredAuthoringFile>> ReadSpreadsheetAsync(StructuredAuthoringSpreadsheet spreadsheet, CancellationToken ct)
        {
            Reads++;
            Assert.Equal(Proposal?.Spreadsheet, spreadsheet);
            var bytes = hasHeader ? "Concepto,Identificador\nDos,A\n"u8.ToArray() : "Dos,A\n"u8.ToArray();
            return Task.FromResult<Result<StructuredAuthoringFile>>(new StructuredAuthoringFile("opciones.csv", new MemoryStream(bytes, writable: false)));
        }
    }

    [Fact]
    public async Task With_the_person_s_barrier_taken_both_routes_answer_busy_without_reading_the_file_and_a_free_one_is_given_back()
    {
        var (client, tenantId, userId) = await BusinessAsync();
        using var http = client;
        var catalogId = Guid.NewGuid();
        var key = Guid.NewGuid();
        await using (Taken(await TakeAsync(tenantId, userId, FormWorkLeaseKind.Export)))
        {
            using (var preview = await client.PostAsync(Catalogs + catalogId + "/imports/previews", Form(), Ct))
                (await AssertProblemAsync(preview, HttpStatusCode.Conflict, FormCatalogImportErrors.BusyCode)).Dispose();

            using var apply = new HttpRequestMessage(HttpMethod.Post, Catalogs + catalogId + "/imports") { Content = Form() };
            apply.Headers.Add("Idempotency-Key", key.ToString());
            using (var applied = await client.SendAsync(apply, Ct))
                (await AssertProblemAsync(applied, HttpStatusCode.Conflict, FormCatalogImportErrors.BusyCode)).Dispose();
            // La idempotencia no corrió: no leyó el formulario ni reservó la clave.
            Assert.Equal(0L, await ReservationsAsync(key));
        }

        using (var free = await client.PostAsync(Catalogs + catalogId + "/imports/previews", Form(), Ct))
            Assert.DoesNotContain(free.StatusCode, new[] { HttpStatusCode.Conflict, HttpStatusCode.TooManyRequests });
        // El pedido que pasó soltó la barrera al terminar.
        await using var after = Taken(await TakeAsync(tenantId, userId, FormWorkLeaseKind.Preview));
    }

    [Fact]
    public async Task With_its_organization_full_the_route_answers_429_too_many_at_once_with_retry_after()
    {
        var (client, tenantId, _) = await BusinessAsync();
        using var http = client;
        await using var first = Taken(await TakeAsync(tenantId, Guid.NewGuid(), FormWorkLeaseKind.Preview));
        await using var second = Taken(await TakeAsync(tenantId, Guid.NewGuid(), FormWorkLeaseKind.Export));

        using var refused = await client.PostAsync(Catalogs + Guid.NewGuid() + "/imports/previews", Form(), Ct);
        using var problem = await AssertProblemAsync(refused, HttpStatusCode.TooManyRequests, FormCatalogImportErrors.TooManyAtOnceCode);
        Assert.Equal(TimeSpan.FromSeconds(FormWorkLeaseStore.RetryAfterSeconds), refused.Headers.RetryAfter?.Delta);
        Assert.Equal(FormWorkLeaseStore.RetryAfterSeconds, problem.RootElement.GetProperty("retryAfter").GetInt32());
    }

    [Fact]
    public async Task A_multipart_body_over_eleven_mib_returns_413_file_invalid_on_file_for_preview_and_apply()
    {
        var (client, tenantId, userId) = await BusinessAsync();
        using var http = client;
        var catalog = await FormsTestData.CreateManualAsync(factory, tenantId, "Grande", ("A", "Uno"));
        var oversized = new byte[SpreadsheetLimits.MaxRequestBytes + 1024 * 1024];
        Array.Fill(oversized, (byte)'a');

        // Preview con Content-Length > 11 MiB y Apply en streaming (sin Content-Length): ambos responden 413 FileInvalid en file (KAN-146).
        using (var previewForm = OversizedForm(oversized, withLength: true))
        using (var preview = await client.PostAsync($"{Catalogs}{catalog.Id:D}/imports/previews", previewForm, Ct))
        {
            using var problem = await AssertProblemAsync(preview, HttpStatusCode.RequestEntityTooLarge, FormCatalogImportErrors.FileInvalidCode);
            var fileErrors = problem.RootElement.GetProperty("errors").GetProperty("file");
            Assert.Equal(1, fileErrors.GetArrayLength());
            Assert.NotEmpty(fileErrors[0].GetString()!);
        }

        var key = Guid.NewGuid();
        using (var applyForm = OversizedForm(oversized, withLength: false))
        {
            using var applyRequest = new HttpRequestMessage(HttpMethod.Post, $"{Catalogs}{catalog.Id:D}/imports") { Content = applyForm };
            applyRequest.Headers.Add("Idempotency-Key", key.ToString("D"));
            using var apply = await client.SendAsync(applyRequest, Ct);
            using var problem = await AssertProblemAsync(apply, HttpStatusCode.RequestEntityTooLarge, FormCatalogImportErrors.FileInvalidCode);
            var fileErrors = problem.RootElement.GetProperty("errors").GetProperty("file");
            Assert.Equal(1, fileErrors.GetArrayLength());
            Assert.NotEmpty(fileErrors[0].GetString()!);
        }

        // La barrera se soltó y la idempotencia no reservó la clave.
        Assert.Equal(0L, await ReservationsAsync(key));
        await using var after = Taken(await TakeAsync(tenantId, userId, FormWorkLeaseKind.Preview));
    }

    [Fact]
    public async Task The_minimum_upload_rate_applies_on_http1_and_is_skipped_on_http2_where_kestrel_refuses_it()
    {
        var kestrel = new KestrelRequestFeatures();
        using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(kestrel)));
        var (client, _, _) = await BusinessAsync(host);
        using var http = client;

        // Las dos llegan al servicio (el catálogo no existe): en HTTP/2 la velocidad por pedido no se fija, en vez de dar 500.
        foreach (var protocol in new[] { "HTTP/2", "HTTP/1.1" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{Catalogs}{Guid.NewGuid():D}/imports/previews") { Content = Form() };
            request.Headers.Add(KestrelRequestFeatures.ProtocolHeader, protocol);
            using var response = await client.SendAsync(request, Ct);
            Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{protocol}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
        }

        var rate = Assert.Single(kestrel.Rates);
        Assert.Equal(UploadSlotAttribute.MinUploadBytesPerSecond, rate.BytesPerSecond);
        Assert.Equal(UploadSlotAttribute.MinUploadGracePeriod, rate.GracePeriod);
    }

    [Fact]
    public async Task A_request_timeout_while_the_body_is_still_arriving_answers_408_and_frees_the_barrier()
    {
        // El plazo del cuerpo va con un reloj quieto, así vence antes el del pedido: dos segundos de verdad.
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Forms:CatalogFiles:BodyTimeout", "00:00:02");
            builder.UseSetting("Forms:CatalogFiles:RequestTimeout", "00:00:02");
            builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        });
        var (client, tenantId, userId) = await BusinessAsync(host);
        using var http = client;
        using var stalled = new HeldMultipartContent();

        // La cancelación del plazo llega al middleware, que responde 408: no un 200 vacío.
        using var response = await client.PostAsync($"{Catalogs}{Guid.NewGuid():D}/imports/previews", stalled, Ct)
            .WaitAsync(TimeSpan.FromSeconds(30), Ct);
        (await AssertProblemAsync(response, HttpStatusCode.RequestTimeout, "Request.Invalid")).Dispose();
        await using var after = Taken(await TakeAsync(tenantId, userId, FormWorkLeaseKind.Preview));
    }

    [Fact]
    public async Task Four_stalled_uploads_across_two_organizations_time_out_and_free_the_installation_for_a_third_organization()
    {
        var clock = new FakeTimeProvider(TimeProvider.System.GetUtcNow());
        var bodyTimeout = TimeSpan.FromMinutes(2);
        var reads = new PreviewBodyReads();
        using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Forms:CatalogFiles:MaxPerOrganization", "2");
            builder.UseSetting("Forms:CatalogFiles:MaxPerInstallation", "4");
            builder.UseSetting("Forms:CatalogFiles:BodyTimeout", "00:02:00");
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
                services.AddSingleton<IStartupFilter>(reads);
            });
        });

        // Dos organizaciones toman las 4 barreras de la instalación con cuerpos multipart que no terminan (KAN-147).
        var (org1User1, tenant1, _) = await BusinessAsync(host);
        using var u1 = org1User1;
        using var org1User2 = await MemberOnHostAsync(host, tenant1, Domain.Authorization.Permissions.Forms.CatalogsManage);
        var (org2User1, tenant2, _) = await BusinessAsync(host);
        using var u3 = org2User1;
        using var org2User2 = await MemberOnHostAsync(host, tenant2, Domain.Authorization.Permissions.Forms.CatalogsManage);
        var (org3User, _, _) = await BusinessAsync(host);
        using var u5 = org3User;

        var stalled = new[] { new HeldMultipartContent(), new HeldMultipartContent(), new HeldMultipartContent(), new HeldMultipartContent() };
        try
        {
            var clients = new[] { org1User1, org1User2, org2User1, org2User2 };
            var inFlight = clients.Zip(stalled, (c, body) => c.PostAsync($"{Catalogs}{Guid.NewGuid():D}/imports/previews", body, Ct)).ToArray();
            await Task.WhenAll(stalled.Select(content => content.Started.WaitAsync(TimeSpan.FromSeconds(15), Ct)));

            // Esperar a que las 4 subidas lentas hayan tomado sus barreras y empezado a leer el cuerpo: el plazo del cuerpo se arma
            // antes de la primera lectura, así un solo avance del reloj vence los cuatro.
            var takenAll = await TryWaitUntilAsync(async () =>
                await LeasesAsync(tenant1, tenant2, clock.GetUtcNow().UtcDateTime) == 4);
            Assert.True(takenAll, "The 4 stalled uploads should all acquire their catalog file leases.");
            Assert.True(await TryWaitUntilAsync(() => Task.FromResult(reads.Count >= 4)), "The 4 stalled uploads should start reading.");

            // Mientras las 4 subidas lentas retienen sus barreras, una tercera organización recibe 429 TooManyAtOnce.
            using (var blocked = await org3User.PostAsync($"{Catalogs}{Guid.NewGuid():D}/imports/previews", Form(), Ct))
                (await AssertProblemAsync(blocked, HttpStatusCode.TooManyRequests, FormCatalogImportErrors.TooManyAtOnceCode)).Dispose();

            // Al adelantar el reloj más allá del plazo del cuerpo, las 4 subidas responden 408, sin cortar la conexión.
            clock.Advance(bodyTimeout + TimeSpan.FromSeconds(1));
            foreach (var request in inFlight)
            {
                using var response = await request.WaitAsync(TimeSpan.FromSeconds(15), Ct);
                (await AssertProblemAsync(response, HttpStatusCode.RequestTimeout, "Request.Invalid")).Dispose();
            }

            // Las 4 soltaron su barrera (la fila se borra; una vencida sin soltar quedaría) y la tercera organización entra: llega
            // al servicio, con 404 por el catálogo inexistente.
            Assert.True(await TryWaitUntilAsync(async () => await LeasesAsync(tenant1, tenant2, aliveAtUtc: null) == 0));
            using var third = await org3User.PostAsync($"{Catalogs}{Guid.NewGuid():D}/imports/previews", Form(), Ct);
            Assert.Equal(HttpStatusCode.NotFound, third.StatusCode);
        }
        finally
        {
            foreach (var content in stalled) content.Dispose();
        }
    }

    private static HttpContent OversizedForm(byte[] fileBytes, bool withLength)
    {
        var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(fileBytes), "file", "grande.csv" },
            { new StringContent("Replace"), "mode" },
            { new StringContent("1"), "version" },
            { new StringContent(new string('0', 64)), "sha256" },
        };
        if (withLength) return form;
        var stream = new MemoryStream();
        form.CopyTo(stream, null, CancellationToken.None);
        stream.Position = 0;
        var content = new KestrelRequestFeatures.ChunkedContent(stream, form.Headers.ContentType!);
        form.Dispose();
        return content;
    }

    private sealed class HeldMultipartContent : HttpContent
    {
        private const string Boundary = "held-catalog-upload";
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public HeldMultipartContent()
        {
            Headers.ContentType = MediaTypeHeaderValue.Parse($"multipart/form-data; boundary={Boundary}");
        }

        public Task Started => _started.Task;

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            var start = $"--{Boundary}\r\nContent-Disposition: form-data; name=\"mode\"\r\n\r\nAppend\r\n"
                + $"--{Boundary}\r\nContent-Disposition: form-data; name=\"version\"\r\n\r\n1\r\n"
                + $"--{Boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"lento.csv\"\r\nContent-Type: text/csv\r\n\r\ncode,text\n";
            await stream.WriteAsync(Encoding.UTF8.GetBytes(start));
            await stream.FlushAsync();
            _started.TrySetResult();
            await _released.Task;
        }

        protected override bool TryComputeLength(out long length) { length = 0; return false; }

        protected override void Dispose(bool disposing)
        {
            _released.TrySetResult();
            base.Dispose(disposing);
        }
    }

    private static async Task<bool> TryWaitUntilAsync(Func<Task<bool>> condition)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        while (!deadline.IsCancellationRequested)
        {
            if (await condition()) return true;
            try { await Task.Delay(50, deadline.Token); }
            catch (OperationCanceledException) when (!Ct.IsCancellationRequested) { return false; }
        }
        return false;
    }

    private Task<(HttpClient Client, Guid TenantId, Guid UserId)> BusinessAsync() => BusinessAsync(factory);

    private async Task<(HttpClient Client, Guid TenantId, Guid UserId)> BusinessAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host)
    {
        var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Barrera " + Guid.NewGuid().ToString("N")[..8], Ct);
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ITenantFeatureRepository>().Add(
                    TenantFeature.Create(tenantId, "forms", true, TenantFeatureSource.Manual, null).Value);
                services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System,
                    Guid.Empty, tenantId, "Forms file slot fixture", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        return (client, tenantId, owner.UserId);
    }

    private async Task<HttpClient> MemberOnHostAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host, Guid tenantId, string permission)
    {
        var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        using (var scope = factory.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var role = Domain.Authorization.Role.Create("Rol " + Guid.NewGuid().ToString("N")[..8], null, Domain.Authorization.RoleScope.Organization, null, [permission]).Value;
                var db = services.GetRequiredService<Infrastructure.Persistence.ApplicationDbContext>();
                db.Add(role);
                db.Add(Domain.Authorization.RoleAssignment.Assign(memberId, role.Id, role.Scope, null, null).Value);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        }
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        return client;
    }

    private static MultipartFormDataContent Form() => new()
    {
        { new ByteArrayContent("code,text\nA,Uno\n"u8.ToArray()), "file", "opciones.csv" },
        { new StringContent("Append"), "mode" },
        { new StringContent("1"), "version" },
    };

    private static async Task<JsonDocument> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == status, $"Expected {(int)status}, got {(int)response.StatusCode}: {body}");
        var problem = JsonDocument.Parse(body);
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
        return problem;
    }

    private async Task<Result<IAsyncDisposable>> TakeAsync(Guid tenantId, Guid userId, FormWorkLeaseKind kind)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<IFormWorkLease>().TryTakeAsync(userId, kind, Ct);
    }

    private static IAsyncDisposable Taken(Result<IAsyncDisposable> result)
    {
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }

    /// <summary>Las barreras de las dos organizaciones: con <paramref name="aliveAtUtc"/>, solo las vigentes; sin él, todas las filas.</summary>
    private async Task<long> LeasesAsync(Guid tenant1, Guid tenant2, DateTime? aliveAtUtc)
    {
        await using var admin = new NpgsqlConnection(factory.AdminConnectionString);
        await admin.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT count(*) FROM tenant."FormWorkLeases"
            WHERE "TenantId" IN (@t1, @t2) AND (@now IS NULL OR "ExpiresAtUtc" > @now)
            """, admin);
        command.Parameters.AddWithValue("t1", tenant1);
        command.Parameters.AddWithValue("t2", tenant2);
        command.Parameters.Add(new NpgsqlParameter("now", NpgsqlTypes.NpgsqlDbType.TimestampTz) { Value = (object?)aliveAtUtc ?? DBNull.Value });
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    /// <summary>
    /// Cuenta las vistas previas cuyo cuerpo empezó a leerse. La barrera arma el plazo del cuerpo antes de leerlo, así que
    /// contadas todas, un avance del reloj las vence a todas.
    /// </summary>
    private sealed class PreviewBodyReads : IStartupFilter
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                if (context.Request.Path.Value?.EndsWith("/imports/previews", StringComparison.Ordinal) == true)
                    context.Request.Body = new FirstRead(context.Request.Body, () => Interlocked.Increment(ref _count));
                await nextMiddleware(context);
            });
            next(app);
        };

        private sealed class FirstRead(Stream inner, Action started) : Stream
        {
            private int _started;

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override int Read(byte[] buffer, int offset, int count) => Started() ? inner.Read(buffer, offset, count) : 0;

            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
                Started() ? inner.ReadAsync(buffer, cancellationToken) : ValueTask.FromResult(0);

            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
                ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

            private bool Started()
            {
                if (Interlocked.Exchange(ref _started, 1) == 0) started();
                return true;
            }
        }
    }

    private async Task<long> ReservationsAsync(Guid key)
    {
        await using var admin = new NpgsqlConnection(factory.AdminConnectionString);
        await admin.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""SELECT count(*) FROM platform."IdempotencyKeys" WHERE "Key" = @key""", admin);
        command.Parameters.AddWithValue("key", key);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }
}
