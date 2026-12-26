using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// Una base con RabbitMQ real y ningún trabajo por reloj: el aviso del tope que no despierta una señal propia queda pendiente. El gasto
/// se cierra como lo cierra un turno, y cada cambio pasa por la ruta que usa una persona.
/// </summary>
internal sealed class AssistantBudgetWorld : IAsyncDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    private readonly ApiFactory _factory = new() { BackgroundJobs = false };
    private readonly string _destinationKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    private readonly List<HttpClient> _clients = [];
    private HttpClient? _operator;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public WebApplicationFactory<Program> Host { get; private set; } = null!;

    internal sealed record Person(HttpClient Client, AccountJourney Account)
    {
        public Guid Id => Account.UserId;
        public string Email => Account.Email.Value;
    }

    internal sealed record Notice(Guid AlertId, AssistantKeyFunding Funding, int Threshold, Guid MessageId, OutboxStatus Status, string To);

    public static async Task<AssistantBudgetWorld> StartAsync(bool transport = true, Action<IWebHostBuilder>? configure = null)
    {
        var world = new AssistantBudgetWorld();
        await world._factory.InitializeAsync();
        world.Host = world.NewHost(transport, configure);
        return world;
    }

    /// <summary>
    /// Otra copia de la Api sobre la misma base y el mismo RabbitMQ, con la misma clave técnica del destino. Sin transporte guarda sus
    /// señales y no publica ni consume, como una copia que se cae justo después de confirmar.
    /// </summary>
    public WebApplicationFactory<Program> NewHost(bool transport = true, Action<IWebHostBuilder>? configure = null) =>
        _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Authentication:LoginCode:HashKey", _destinationKey);
            if (!transport) builder.UseSetting("FileDispatch:Enabled", "false");
            configure?.Invoke(builder);
        });

    public HttpClient NewClient()
    {
        var client = Host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        _clients.Add(client);
        return client;
    }

    /// <summary>Una persona con su correo verificado y la sesión abierta.</summary>
    public async Task<Person> PersonAsync()
    {
        var client = NewClient();
        return new Person(client, await AccountJourney.RegisterAsync(Host, client, Ct));
    }

    /// <summary>Una organización con su Dueño, el Asistente prendido desde Plataforma y la sesión del Dueño adentro.</summary>
    public async Task<Guid> OrganizationAsync(Person owner, string name)
    {
        var id = await OrganizationJourney.StageAsync(Host, owner.Account, name, Ct);
        await SetModuleAsync(id, enabled: true);
        await AccountJourney.AuthorizeAsync(owner.Client, "business", Ct, id);
        return id;
    }

    /// <summary>Una organización cuyo Dueño no tiene dónde recibir el aviso, con el aviso del 80 % ya pendiente.</summary>
    public async Task<(Person Owner, Guid Id)> StrandedAsync(string name)
    {
        var owner = await PersonAsync();
        var id = await OrganizationAsync(owner, name);
        await RemoveEmailAsync(owner);
        await SpendAsync(id, owner.Id, 80);
        return (owner, id);
    }

    /// <summary>Cierra una consulta que lleva el gasto del mes a ese porcentaje del tope, como la cierra un turno.</summary>
    public async Task SpendAsync(Guid organizationId, Guid userId, int percent, AssistantKeyFunding funding = AssistantKeyFunding.OwnKey,
        IServiceProvider? host = null)
    {
        await using var scope = (host ?? Host.Services).CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var organization = services.GetRequiredService<ITenantScope>().Enter(organizationId);
        await CompleteAsync(services, new AssistantFinancialBinding(userId, Access.Business, organizationId), funding, percent,
            (db, start) => db.Set<AssistantBudgetMonth>().SingleOrDefaultAsync(row => row.OrganizationId == organizationId && row.StartUtc == start, Ct),
            start => AssistantBudgetMonth.Create(organizationId, DateOnly.FromDateTime(start), "UTC", start, start.AddMonths(1)));
    }

    /// <summary>Lo mismo para Personas: el tope de todas las cuentas, que paga Plataforma.</summary>
    public async Task SpendPersonalAsync(Person person, int percent)
    {
        await AccountJourney.AuthorizeAsync(person.Client, "consumer", Ct);
        var spaceId = await AssistantTestData.ActiveTenantAsync(person.Client);
        await using var scope = Host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var space = services.GetRequiredService<ITenantScope>().Enter(spaceId);
        await CompleteAsync(services, new AssistantFinancialBinding(person.Id, Access.Consumer, spaceId), AssistantKeyFunding.PlatformKey, percent,
            (db, start) => db.Set<AssistantBudgetMonth>()
                .SingleOrDefaultAsync(row => row.Scope == AssistantBudgetScope.Personal && row.StartUtc == start, Ct),
            start => AssistantBudgetMonth.CreatePersonal(DateOnly.FromDateTime(start), start, start.AddMonths(1)));
    }

    private static async Task CompleteAsync(IServiceProvider services, AssistantFinancialBinding binding, AssistantKeyFunding funding,
        int percent, Func<ApplicationDbContext, DateTime, Task<AssistantBudgetMonth?>> find, Func<DateTime, AssistantBudgetMonth> open)
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        var work = services.GetRequiredService<IUnitOfWork>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var startUtc = new DateTime(nowUtc.Year, nowUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var operationId = Guid.CreateVersion7();
        Assert.True((await work.ExecuteInTransactionAsync(async _ =>
        {
            var month = await find(db, startUtc);
            if (month is null)
            {
                month = open(startUtc);
                db.Add(month);
            }

            var operation = AssistantFinancialOperation.Create(operationId, binding, funding, DateOnly.FromDateTime(nowUtc), 50, month.Id,
                Usd(100), Usd(0), Price(), null, nowUtc);
            operation.MarkInvoked();
            db.AddRange(operation, AssistantFinancialCall.Create(operationId, 1, false, Price(), 0, 0, Usd(percent)));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        Assert.True((await work.ExecuteInTransactionAsync(ct =>
            services.GetRequiredService<AssistantUsageWriter>().CompleteAsync(binding, operationId, ct), CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    internal static Money Usd(decimal amount) => new(amount, CurrencyCode.Create("USD").Value);

    private static AssistantPriceSnapshot Price() => AssistantPriceSnapshot.Create(Guid.CreateVersion7(), "fixture-budget", "price-v1",
        Usd(.1m), Usd(.5m), Usd(.1m), Usd(.2m), Usd(.01m), null, null, null, null, null, null);

    /// <summary>Los correos del tope que quedaron en la cola de salida, los de una organización o los de Personas.</summary>
    public async Task<IReadOnlyList<Notice>> NoticesAsync(Guid? organizationId)
    {
        await using var scope = Host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var protector = scope.ServiceProvider.GetRequiredService<IPayloadProtector>();
        var rows = await (from delivery in db.Set<AssistantBudgetDelivery>().AsNoTracking()
                          join alert in db.Set<AssistantBudgetAlert>() on delivery.AlertId equals alert.Id
                          join message in db.OutboxMessages on delivery.MessageId equals message.Id
                          where alert.OrganizationId == (organizationId ?? Guid.Empty)
                          orderby alert.Threshold, message.Id
                          select new { alert.Id, alert.Funding, alert.Threshold, MessageId = message.Id, message.Status, message.EncryptedPayload })
            .ToArrayAsync(Ct);
        return [.. rows.Select(row => new Notice(row.Id, row.Funding, row.Threshold, row.MessageId, row.Status,
            JsonSerializer.Deserialize<EmailMessage>(protector.Unprotect(row.EncryptedPayload))!.To))];
    }

    /// <summary>
    /// Espera los correos y después a que no quede nada en camino: así un segundo correo de la misma señal, o de una repetida, se ve.
    /// </summary>
    public async Task<IReadOnlyList<Notice>> WaitForNoticesAsync(Guid? organizationId, int expected, DateTime? since = null)
    {
        await TryUntilAsync(async () => (await NoticesAsync(organizationId)).Count >= expected);
        await QuietAsync(since);
        var notices = await NoticesAsync(organizationId);
        Assert.True(notices.Count == expected, $"Expected {expected} notices and found {notices.Count}.");
        return notices;
    }

    /// <summary>
    /// Espera a que no quede en camino ningún aviso del Asistente. La cola es común: un cambio de destinatario también le deja uno a
    /// WhatsApp, que acá está apagado y no lo consume. No cuenta lo agendado para más adelante ni, con <paramref name="since"/>, lo de
    /// antes, que se perdió con la cola.
    /// </summary>
    public async Task QuietAsync(DateTime? since = null) => Assert.True(await TryUntilAsync(async () => await ScalarAsync<long>($"""
        SELECT count(*) FROM dispatch.dispatch_events e LEFT JOIN dispatch.dispatch_effects f USING (origin, effect_key, revision)
        WHERE e.contract LIKE 'assistant.%' AND e.queue = 'work' AND coalesce(f.status, 'ready') IN ('ready', 'sending') AND e.inserted_at >= '{since ?? DateTime.UnixEpoch:O}'
          AND coalesce(greatest(e.delivery_at, f.not_before), now()) <= now() + interval '1 second'
        """) == 0), "The work queue never became quiet.");

    public static async Task<bool> TryUntilAsync(Func<Task<bool>> ready)
    {
        var waited = Stopwatch.StartNew();
        while (!await ready())
        {
            if (waited.Elapsed > Patience) return false;
            await Task.Delay(50, Ct);
        }

        return true;
    }

    public async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = await AdminConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(Ct))!;
    }

    public async Task ExecuteAsync(string sql)
    {
        await using var connection = await AdminConnectionAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }

    public async Task<NpgsqlConnection> AdminConnectionAsync()
    {
        var connection = new NpgsqlConnection(_factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        return connection;
    }

    public async Task SaveAsync(Func<IServiceProvider, CancellationToken, Task> write, Guid? organizationId = null)
    {
        await using var scope = Host.Services.CreateAsyncScope();
        using var organization = organizationId is { } id ? scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(id) : null;
        Assert.True((await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await write(scope.ServiceProvider, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
    }

    /// <summary>Se queda sin correo, como quien entra solo con su teléfono.</summary>
    public Task RemoveEmailAsync(Person person) => SaveAsync(async (services, ct) =>
    {
        var db = services.GetRequiredService<ApplicationDbContext>();
        db.LoginMethods.RemoveRange(await db.LoginMethods.Where(row => row.UserId == person.Id && row.Type == LoginMethodType.Email).ToArrayAsync(ct));
    });

    /// <summary>Agrega un correo en «Mi cuenta» y lo verifica con el código que recibe.</summary>
    public async Task VerifyEmailAsync(Person person, string email)
    {
        using var added = await AccountJourney.PostAsync(person.Client, "/api/me/login-methods", new { email }, Ct);
        Assert.True(added.StatusCode == HttpStatusCode.Accepted, await added.Content.ReadAsStringAsync(Ct));
        var methodId = (await added.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("methodId").GetGuid();
        var code = await PickupCodeReader.ReadAsync(Host.Services, email, Ct);
        using var verified = await AccountJourney.PostAsync(person.Client, $"/api/me/login-methods/{methodId}/verify", new { code }, Ct);
        Assert.True(verified.IsSuccessStatusCode, await verified.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>El correo del Dueño pasa a gestionarlo otra organización, de la que es miembro.</summary>
    public async Task ManageEmailAsync(Person person, Guid managerId)
    {
        await AddMemberAsync(managerId, person.Id);
        await SaveAsync(async (services, ct) => (await services.GetRequiredService<ApplicationDbContext>().LoginMethods
            .SingleAsync(row => row.UserId == person.Id && row.Type == LoginMethodType.Email, ct)).AssignManagedByOrganization(managerId));
    }

    /// <summary>Suma a alguien como miembro activo, sin roles.</summary>
    public async Task<Guid> AddMemberAsync(Guid organizationId, Guid userId)
    {
        var member = Member.Invite(userId);
        await SaveAsync((services, _) =>
        {
            Assert.True(member.Activate(services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime).IsSuccess);
            services.GetRequiredService<IMemberRepository>().Add(member);
            return Task.CompletedTask;
        }, organizationId);
        return member.Id;
    }

    public async Task<Guid> OwnerRoleAsync(Guid organizationId)
    {
        await using var scope = Host.Services.CreateAsyncScope();
        using var organization = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Roles
            .Where(role => role.IsSystemRole && role.Name == SystemRoles.TenantAdmin).Select(role => role.Id).SingleAsync(Ct);
    }

    /// <summary>«Guardar cambios» del usuario, con esos roles de la organización.</summary>
    public static async Task SaveRolesAsync(Person administrator, Guid memberId, params Guid[] roleIds)
    {
        using var saved = await administrator.Client.PutAsJsonAsync($"/api/users/{memberId}",
            new { roleIds, companies = Array.Empty<object>(), version = await MemberVersionAsync(administrator, memberId) }, Ct);
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
    }

    public static async Task SetMemberAsync(Person administrator, Guid memberId, bool isActive)
    {
        using var saved = await administrator.Client.PutAsJsonAsync($"/api/users/{memberId}/status",
            new { isActive, version = await MemberVersionAsync(administrator, memberId) }, Ct);
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct));
    }

    private static async Task<uint> MemberVersionAsync(Person administrator, Guid memberId) =>
        (await administrator.Client.GetFromJsonAsync<JsonElement>($"/api/users/{memberId}", Ct)).GetProperty("version").GetUInt32();

    /// <summary>Invita un correo con esos roles.</summary>
    public static async Task InviteAsync(Person administrator, string email, params Guid[] roleIds)
    {
        using var invited = await AccountJourney.PostAsync(administrator.Client, "/api/users/invitations",
            new { email, roleIds, companies = Array.Empty<object>() }, Ct);
        Assert.True(invited.StatusCode == HttpStatusCode.Created, await invited.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>La persona invitada entra con el código que recibe en su correo: eso acepta la invitación.</summary>
    public async Task AcceptInvitationAsync(string email)
    {
        var client = NewClient();
        using var requested = await AccountJourney.PostAsync(client, "/api/auth/login-code", new { email }, Ct);
        Assert.True(requested.StatusCode == HttpStatusCode.Accepted, await requested.Content.ReadAsStringAsync(Ct));
        var code = await PickupCodeReader.ReadAsync(Host.Services, email, Ct);
        using var verified = await AccountJourney.PostAsync(client, "/api/auth/login-code/verify",
            new { email, code, returnUrl = "/connect/authorize?client_id=web&access=business" }, Ct);
        Assert.True(verified.StatusCode == HttpStatusCode.OK, await verified.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>Pide la baja de la cuenta y devuelve cómo cancelarla con su comprobante, sin sesión.</summary>
    public async Task<Func<Task>> RequestDeletionAsync(Person person)
    {
        var secrets = Host.Services.GetRequiredService<ISecureTokenGenerator>();
        var secret = secrets.Generate();
        await SaveAsync(async (services, ct) =>
        {
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            Assert.True((await services.GetRequiredService<IUserRepository>()
                .RequestDeletionAsync(person.Id, "Prueba de los avisos del tope", nowUtc, 30, ct)).IsSuccess);
            services.GetRequiredService<IAccountDeletionCancelTicketRepository>()
                .Add(AccountDeletionCancelTicket.Issue(person.Id, secrets.Hash(secret), nowUtc, "/invitacion"));
        });
        return async () =>
        {
            using var cancelled = await AccountJourney.PostAsync(NewClient(), "/api/auth/deletion/cancel", new { cancelTicket = secret }, Ct);
            Assert.True(cancelled.StatusCode == HttpStatusCode.OK, await cancelled.Content.ReadAsStringAsync(Ct));
        };
    }

    /// <summary>Un operador suspende o reactiva la cuenta desde Plataforma.</summary>
    public async Task SetAccountAsync(Guid userId, bool isActive)
    {
        using var changed = await PlatformJourney.PostAsync(await OperatorAsync(),
            $"/api/platform/accounts/{userId}/{(isActive ? "reactivate" : "suspend")}", new { reason = "Prueba de los avisos del tope" }, Ct);
        Assert.True(changed.IsSuccessStatusCode, await changed.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>Un operador suspende o reactiva la organización desde Plataforma.</summary>
    public async Task SetOrganizationAsync(Guid organizationId, bool isActive)
    {
        uint version;
        await using (var scope = Host.Services.CreateAsyncScope())
            version = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Tenants
                .Where(row => row.Id == organizationId).Select(row => row.Version).SingleAsync(Ct);
        using var changed = await PlatformJourney.PostAsync(await OperatorAsync(),
            $"/api/platform/tenants/{organizationId}/{(isActive ? "reactivate" : "suspend")}",
            new { version, reason = "Prueba de los avisos del tope" }, Ct);
        Assert.True(changed.IsSuccessStatusCode, await changed.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>Un operador prende o apaga el Asistente de una organización desde Plataforma.</summary>
    public async Task SetModuleAsync(Guid organizationId, bool enabled)
    {
        var platform = await OperatorAsync();
        var path = $"/api/platform/tenants/{organizationId}/features";
        var version = (await platform.GetFromJsonAsync<JsonElement>(path, Ct)).EnumerateArray()
            .Single(row => row.GetProperty("key").GetString() == AssistantFeature.Key).GetProperty("version").GetUInt32();
        using var saved = await platform.PutAsJsonAsync($"{path}/{AssistantFeature.Key}",
            new { enabled, source = "Manual", version, reason = "Prueba de los avisos del tope" }, Ct);
        await SavedVersion.ReadAsync(saved, Ct);
    }

    /// <summary>Un operador carga el correo de soporte, que recibe los avisos de lo que paga Plataforma.</summary>
    public async Task SetSupportEmailAsync(string? supportEmail)
    {
        var platform = await OperatorAsync();
        var settings = await platform.GetFromJsonAsync<JsonElement>("/api/platform/settings", Ct);
        using var saved = await platform.PutAsJsonAsync("/api/platform/settings", new
        {
            consumerSignup = settings.GetProperty("consumerSignup").GetString(),
            businessSignup = settings.GetProperty("businessSignup").GetString(),
            maxOwnedOrganizations = settings.GetProperty("maxOwnedOrganizations").GetInt32(),
            salesEmail = "ventas@example.test",
            supportEmail,
            version = settings.GetProperty("version").GetUInt32(),
            reason = "Prueba de los avisos del tope",
        }, Ct);
        await SavedVersion.ReadAsync(saved, Ct);
    }

    private async Task<HttpClient> OperatorAsync()
    {
        if (_operator is not null) return _operator;
        var client = NewClient();
        var account = await AccountJourney.RegisterAsync(Host, client, Ct);
        await PlatformOperators.GrantAsync(Host.Services, account.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        return _operator = client;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var client in _clients) client.Dispose();
        await _factory.DisposeAsync();
    }
}
