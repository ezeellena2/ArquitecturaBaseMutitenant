using ArquitecturaBaseMultitenant.Domain.Platform;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Services.Invitations;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// ADR 0062: a los 30 días de vencida su invitación, quien no entró sale solo de la organización, salvo que le hayan cargado algún
/// dato. Esa persona sigue como «Invitación vencida» hasta que se lo vacíen o alguien revoque la invitación, la reenvíe o la quite.
/// </summary>
public sealed partial class FormsMembershipEndTests
{
    private const string PersonData = "/api/organization/forms/person-data";

    [Fact]
    public async Task Whoever_has_data_is_not_purged_with_an_account_or_without_one_and_keeps_their_roles_and_companies()
    {
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Vencidas con datos");
        using var client = owner;
        using var invitedClient = FormsTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, invitedClient, Ct);
        var companyId = await OrganizationJourney.CreateCompanyAsync(client, "Delta S.A.", Ct);
        var roleId = await CreateRoleAsync(client, RoleScope.Organization, null, Permissions.Users.Read);
        var companyRoleId = await CreateRoleAsync(client, RoleScope.SpecificCompany, companyId, Permissions.Company.Members.Read);
        object[] companies = [new { companyId, roleIds = new[] { companyRoleId } }];
        var withoutAccount = await InviteAsync(client, tenantId, NewEmail("sin-cuenta"), [roleId], companies);
        var withAccount = await InviteAsync(client, tenantId, account.Email.Value, [roleId], companies);
        var withoutData = await InviteAsync(client, tenantId, NewEmail("sin-datos"), [roleId], companies);
        await SeedValuesAsync(tenantId, withoutAccount.MemberId);
        await SeedValuesAsync(tenantId, withAccount.MemberId);
        foreach (var (invitationId, _) in new[] { withoutAccount, withAccount, withoutData })
            await ExpireLongAgoAsync(tenantId, invitationId, recorded: false);

        await DueInvitations.RecordAsync(factory.Services, Ct);
        await RunAsync<InvitationRetentionJob>(factory.Services);
        await RunAsync<InvitationRetentionJob>(factory.Services);

        var expected = new[] { withoutAccount.MemberId, withAccount.MemberId }.Order()
            .Select(memberId => (memberId, roleId, companyId, companyRoleId));
        Assert.Equal(expected, await ListExpiredAsync(client));
        Assert.Equal(nameof(MemberStatus.Removed), await StatusAsync(tenantId, withoutData.MemberId));
        // El vencimiento queda en la auditoría una sola vez, también el de las que se conservan.
        foreach (var (invitationId, _) in new[] { withoutAccount, withAccount, withoutData })
            Assert.Equal(1L, await ScalarAsync(tenantId, $"""
                SELECT count(*) FROM tenant."AuditEntries" WHERE "EntityId" = @id
                AND "Changes" -> 'Status' ->> 'new' = '{AuditChangeKeys.ExpiredInvitationStatus}'
                """, invitationId));

        // Reenviarla la vuelve a invitar sin perder sus datos. Revocar o quitar a mano la sacan con ellos, como a cualquiera.
        using var resent = await AccountJourney.PostAsync(client, $"/api/users/invitations/{withoutAccount.InvitationId:D}/resend", new { }, Ct);
        Assert.True(resent.IsSuccessStatusCode, await resent.Content.ReadAsStringAsync(Ct));
        Assert.True(await HasValuesAsync(tenantId, withoutAccount.MemberId));
        await RevokeAsync(client, await resent.Content.ReadFromJsonAsync<Guid>(Ct));
        await RemoveAsync(client, withAccount.MemberId);

        Assert.Empty(await ListExpiredAsync(client));
        Assert.False(await HasValuesAsync(tenantId, withoutAccount.MemberId));
        Assert.False(await HasValuesAsync(tenantId, withAccount.MemberId));
    }

    /// <summary>
    /// El valor de un dato dado de baja sigue guardado por si vuelve, así que también cuenta. Al vaciarle el último queda una fila sin
    /// ningún valor, que no cuenta y se va con la persona.
    /// </summary>
    [Fact]
    public async Task Emptying_the_data_of_whoever_was_kept_lets_them_go_in_the_next_run()
    {
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Vaciar los datos");
        using var client = owner;
        var zone = await CreateDataAsync(client, "Zona");
        var (invitationId, memberId) = await InviteAsync(client, tenantId, NewEmail("vaciada"));
        using var saved = await SaveValueAsync(client, memberId, zone.Id, "Norte", version: null);
        await ExpireLongAgoAsync(tenantId, invitationId);

        await RunAsync<InvitationRetentionJob>(factory.Services);
        Assert.Equal(nameof(MemberStatus.Invited), await StatusAsync(tenantId, memberId));

        var deactivated = await SetDataActiveAsync(client, zone, isActive: false);
        await RunAsync<InvitationRetentionJob>(factory.Services);
        Assert.Equal(nameof(MemberStatus.Invited), await StatusAsync(tenantId, memberId));

        await SetDataActiveAsync(client, deactivated, isActive: true);
        using var emptied = await SaveValueAsync(client, memberId, zone.Id, null, await VersionInAsync(saved));
        Assert.True(await HasValuesAsync(tenantId, memberId), "Al vaciar los datos tiene que quedar la fila, sin valores.");

        await RunAsync<InvitationRetentionJob>(factory.Services);
        Assert.Equal(nameof(MemberStatus.Removed), await StatusAsync(tenantId, memberId));
        Assert.False(await HasValuesAsync(tenantId, memberId));
    }

    /// <summary>
    /// Cargar un dato y purgar a la vez, en los dos órdenes: quien llega segundo espera el bloqueo de la persona. Si llegó primero el
    /// dato, la persona se queda con él. Si llegó primero la purga, quien lo carga ya no la encuentra y no se guarda nada.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Saving_data_while_the_purge_arrives_never_loses_what_was_saved(bool savedFirst)
    {
        var memberId = Guid.Empty;
        var hold = new CommitHold(context => savedFirst
            ? context.ChangeTracker.Entries<FormPersonDataValues>().Any(entry => entry.Entity.MemberId == memberId)
            : context.ChangeTracker.Entries<Member>().Any(entry => entry.Entity.Id == memberId && entry.Entity.Status == MemberStatus.Removed));
        await using var host = factory.WithWebHostBuilder(hold.Install);
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, host, "Cargar y purgar");
        using var client = owner;
        var zone = await CreateDataAsync(client, "Zona");
        (var invitationId, memberId) = await InviteAsync(client, tenantId, NewEmail("a-la-vez"));
        await ExpireLongAgoAsync(tenantId, invitationId);

        var (first, second) = savedFirst
            ? await hold.RaceAsync(host.Services, SaveAsync, PurgeAsync, Ct)
            : await hold.RaceAsync(host.Services, PurgeAsync, SaveAsync, Ct);

        Assert.True(hold.SecondWaited, savedFirst ? "La purga no esperó a quien carga." : "La carga no esperó a la purga.");
        await Task.WhenAll(first, second);
        Assert.Equal(savedFirst ? HttpStatusCode.OK : HttpStatusCode.NotFound, await (savedFirst ? first : second));
        Assert.Equal(savedFirst, await HasValuesAsync(tenantId, memberId));
        Assert.Equal(savedFirst ? nameof(MemberStatus.Invited) : nameof(MemberStatus.Removed), await StatusAsync(tenantId, memberId));
        Assert.Equal(savedFirst ? 1L : 0L, await ScalarAsync(tenantId,
            """SELECT count(*) FROM tenant."Invitations" WHERE "Id" = @id""", invitationId));

        async Task<HttpStatusCode> SaveAsync()
        {
            using var response = await PutValueAsync(client, memberId, zone.Id, "Norte", version: null);
            return response.StatusCode;
        }

        async Task<HttpStatusCode> PurgeAsync()
        {
            await RunAsync<InvitationRetentionJob>(host.Services);
            return HttpStatusCode.NoContent;
        }
    }

    /// <summary>
    /// «Quitar» y la purga a la vez sobre la misma persona. La primera se frena justo antes de guardar, que es donde se cruzaban: una
    /// ya tenía la fila de la invitación y esperaba el bloqueo de sus datos, y la otra, al revés (40P01). La segunda espera al miembro
    /// sin tener todavía nada de la primera, y la membresía termina una sola vez.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Removing_a_person_while_the_purge_arrives_ends_their_membership_once_in_either_order(bool removedFirst)
    {
        var memberId = Guid.Empty;
        var hold = new CommitHold(context => context.ChangeTracker.Entries<Member>().Any(entry => entry.Entity.Id == memberId
            && entry.Entity.Status == MemberStatus.Removed), beforeSaving: true);
        await using var host = factory.WithWebHostBuilder(hold.Install);
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, host, "Quitar y purgar");
        using var client = owner;
        (var invitationId, memberId) = await InviteAsync(client, tenantId, NewEmail("a-la-vez"));
        await ExpireLongAgoAsync(tenantId, invitationId);
        var version = await VersionOfAsync(client, memberId);

        var (first, second) = removedFirst
            ? await hold.RaceAsync(host.Services, () => RemoveByHandAsync(client, memberId, version), PurgeStepByStepAsync, Ct)
            : await hold.RaceAsync(host.Services, PurgeStepByStepAsync, () => RemoveByHandAsync(client, memberId, version), Ct);

        Assert.True(hold.SecondWaited, "La segunda no esperó a la primera.");
        await Task.WhenAll(first, second);
        // Quien llega tarde a quitarla se entera de que ya no está, como si otra persona la hubiera quitado.
        Assert.Equal(removedFirst ? ("204", "0") : ("1", "409 Tenancy.Member.InvalidTransition"), (await first, await second));
        Assert.Equal(nameof(MemberStatus.Removed), await StatusAsync(tenantId, memberId));
        Assert.Equal(removedFirst ? nameof(InvitationStatus.Revoked) : null, await ScalarAsync(tenantId,
            """SELECT "Status" FROM tenant."Invitations" WHERE "Id" = @id""", invitationId));

        // Sin el trabajo, que registraría la falla y seguiría: acá se tiene que ver.
        async Task<string> PurgeStepByStepAsync()
        {
            await using var scope = host.Services.CreateAsyncScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var retention = scope.ServiceProvider.GetRequiredService<IInvitationRetentionService>();
            var expired = Assert.Single((await retention.ListExpiredAsync(after: null, Ct)).Value.Items);
            return (await retention.PurgeExpiredAsync(expired, Ct)).Value ? "1" : "0";
        }
    }

    /// <summary>
    /// Cerrar una invitación que acaba de vencer y «Quitar» a la vez: la cierra quien la revoca o la baja de la cuenta de ese correo. Las
    /// dos registran antes el vencimiento, con la fila tomada, y se frenan ahí, sin el bloqueo de los datos de la persona: es donde se
    /// cruzaban con quien la quita (40P01).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Removing_a_person_while_their_expired_invitation_is_being_closed_waits_for_it(bool byAccountDeletion)
    {
        var memberId = Guid.Empty;
        var hold = new CommitHold(context => context.ChangeTracker.Entries<Member>().Any(entry => entry.Entity.Id == memberId
            && entry.Entity.Status == MemberStatus.Removed));
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            hold.Install(builder);
            // El primero en enterarse de que terminó la membresía, antes que Formularios.
            builder.ConfigureTestServices(services => services.Insert(0, ServiceDescriptor.Scoped<IMembershipEndParticipant>(
                provider => new Held(hold, provider.GetRequiredService<ApplicationDbContext>()))));
        });
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, host, "Cerrar y quitar");
        using var client = owner;
        var email = Email.Create(NewEmail("a-la-vez")).Value;
        (var invitationId, memberId) = await InviteAsync(client, tenantId, email.Value);
        var userId = Guid.Empty;
        if (byAccountDeletion)
        {
            // Creó su cuenta después: la invitación no está atada a ella, y su baja la revoca igual por el correo.
            using var invitedClient = FormsTestData.Client(factory);
            userId = (await AccountJourney.RegisterAsync(factory, invitedClient, Ct, email)).UserId;
        }

        await ExpireLongAgoAsync(tenantId, invitationId, recorded: false);
        var version = await VersionOfAsync(client, memberId);

        var (closed, removed) = await hold.RaceAsync(host.Services, CloseAsync, () => RemoveByHandAsync(client, memberId, version), Ct);

        Assert.True(hold.SecondWaited, "Quitar no esperó a quien cierra la invitación.");
        await Task.WhenAll(closed, removed);
        Assert.Equal(("204", "409 Tenancy.Member.InvalidTransition"), (await closed, await removed));
        Assert.Equal(nameof(MemberStatus.Removed), await StatusAsync(tenantId, memberId));

        async Task<string> CloseAsync()
        {
            if (!byAccountDeletion) return await DeleteAsync(client, $"/api/users/invitations/{invitationId}");
            await RunInTenantAsync(tenantId, commit: true, (services, ct) => DeleteAccountAsync(services, tenantId, userId, ct), host.Services);
            return "204";
        }
    }

    [Fact]
    public async Task The_data_loaded_in_one_organization_does_not_keep_the_person_in_another()
    {
        var (firstOwner, first, _) = await FormsTestData.BusinessAsync(factory, "Con datos");
        using var firstClient = firstOwner;
        var (secondOwner, second, _) = await FormsTestData.BusinessAsync(factory, "Sin datos");
        using var secondClient = secondOwner;
        var email = NewEmail("dos-organizaciones");
        var inFirst = await InviteAsync(firstClient, first, email);
        var inSecond = await InviteAsync(secondClient, second, email);
        await SeedValuesAsync(first, inFirst.MemberId);
        await ExpireLongAgoAsync(first, inFirst.InvitationId);
        await ExpireLongAgoAsync(second, inSecond.InvitationId);

        await RunAsync<InvitationRetentionJob>(factory.Services);

        Assert.Equal(nameof(MemberStatus.Invited), await StatusAsync(first, inFirst.MemberId));
        Assert.True(await HasValuesAsync(first, inFirst.MemberId));
        Assert.Equal(nameof(MemberStatus.Removed), await StatusAsync(second, inSecond.MemberId));
    }

    /// <summary>
    /// Las que se conservan son siempre las primeras del recorrido, porque vencieron antes: una página entera de ellas no corta la
    /// corrida, y a cada persona se la mira una sola vez aunque después se purguen varias.
    /// </summary>
    [Fact]
    public async Task More_people_with_data_than_a_page_do_not_hold_back_the_ones_behind_them()
    {
        const int kept = ExpiredInvitationRemover.PageSize + 1;
        var asked = new ConcurrentQueue<Guid>();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            var real = services.Single(descriptor => descriptor.ServiceType == typeof(IMembershipRetentionParticipant));
            services.Remove(real);
            services.AddScoped<IMembershipRetentionParticipant>(provider => new Recording(
                (IMembershipRetentionParticipant)ActivatorUtilities.CreateInstance(provider, real.ImplementationType!), asked));
        }));
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, host, "Muchas con datos");
        owner.Dispose();
        var people = new List<Guid>();
        await RunInTenantAsync(tenantId, commit: true, (services, _) =>
        {
            var context = services.GetRequiredService<ApplicationDbContext>();
            var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            for (var index = 0; index < kept + 3; index++)
            {
                var member = Member.Invite();
                var invitation = Invitation.Issue(member.Id, ownerId,
                    InvitationIdentity.ForEmail(Email.Create(NewEmail("muchas")).Value), InvitationChannel.Email,
                    $"hash-{Guid.NewGuid():N}", nowUtc.AddDays(-38).AddMinutes(index), TimeSpan.FromDays(7));
                Assert.True(invitation.RecordExpiry(nowUtc));
                context.AddRange(member, invitation);
                people.Add(member.Id);
                if (index >= kept) continue;
                var values = FormPersonDataValues.Create(member.Id);
                Assert.True(values.Apply(new Dictionary<Guid, string?> { [Guid.CreateVersion7()] = "Zona Norte" }));
                context.Add(values);
            }

            return Task.CompletedTask;
        });

        await RunAsync<InvitationRetentionJob>(host.Services);

        Assert.Equal((long)kept, await CountAsync(tenantId, nameof(MemberStatus.Invited)));
        foreach (var memberId in people[kept..])
            Assert.Equal(nameof(MemberStatus.Removed), await StatusAsync(tenantId, memberId));
        Assert.Equal(people.Order(), asked.Where(people.Contains).Order());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_data_keeps_the_person_with_the_module_off_and_in_a_closed_organization(bool closed)
    {
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, closed ? "Cerrada con datos" : "Apagado con datos");
        using var client = owner;
        var withData = await InviteAsync(client, tenantId, NewEmail("con-datos"));
        var withoutData = await InviteAsync(client, tenantId, NewEmail("sin-datos"));
        await SeedValuesAsync(tenantId, withData.MemberId);
        await ExpireLongAgoAsync(tenantId, withData.InvitationId);
        await ExpireLongAgoAsync(tenantId, withoutData.InvitationId);
        if (closed)
            await RunInTenantAsync(tenantId, commit: true, async (services, ct) =>
            {
                var tenant = (await services.GetRequiredService<ITenantRepository>().GetByIdAsync(tenantId, ct))!;
                Assert.True(tenant.Suspend().IsSuccess && tenant.Close().IsSuccess);
            });
        else await FormPublicationExecutionTests.SetFormsEnabledAsync(factory.Services, tenantId, enabled: false);

        await RunAsync<InvitationRetentionJob>(factory.Services);

        Assert.Equal(nameof(MemberStatus.Invited), await StatusAsync(tenantId, withData.MemberId));
        Assert.True(await HasValuesAsync(tenantId, withData.MemberId));
        Assert.Equal(nameof(MemberStatus.Removed), await StatusAsync(tenantId, withoutData.MemberId));
    }

    /// <summary>A quien ya entró, borrarle una invitación que le sobraba no lo saca: tener datos no es motivo para guardarla.</summary>
    [Fact]
    public async Task The_leftover_invitation_of_whoever_already_entered_goes_and_their_data_stays()
    {
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Ya entró");
        using var client = owner;
        using var enteredClient = FormsTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, enteredClient, Ct);
        var (invitationId, memberId) = await InviteAsync(client, tenantId, account.Email.Value);
        await SeedValuesAsync(tenantId, memberId);
        await ExpireLongAgoAsync(tenantId, invitationId);
        Assert.Equal(1L, await ScalarAsync(tenantId, """
            WITH entered AS (UPDATE tenant."Members" SET "Status" = 'Active', "PeriodId" = gen_random_uuid(), "JoinedAtUtc" = now() WHERE "Id" = @id RETURNING 1)
            SELECT count(*) FROM entered
            """, memberId));

        await RunAsync<InvitationRetentionJob>(factory.Services);

        Assert.Equal(0L, await ScalarAsync(tenantId, """SELECT count(*) FROM tenant."Invitations" WHERE "Id" = @id""", invitationId));
        Assert.Equal(nameof(MemberStatus.Active), await StatusAsync(tenantId, memberId));
        Assert.True(await HasValuesAsync(tenantId, memberId));
    }

    private static Task<string> RemoveByHandAsync(HttpClient client, Guid memberId, uint version) =>
        DeleteAsync(client, $"/api/users/{memberId}?version={version}");

    /// <summary>El estado de la respuesta, con su código si falló.</summary>
    private static async Task<string> DeleteAsync(HttpClient client, string path)
    {
        using var response = await client.DeleteAsync(path, Ct);
        if (response.IsSuccessStatusCode) return $"{(int)response.StatusCode}";
        return $"{(int)response.StatusCode} {(await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString()}";
    }

    private static Task<ScheduledJobResult> RunAsync<TJob>(IServiceProvider services) where TJob : IScheduledJob =>
        ActivatorUtilities.CreateInstance<TJob>(services).RunAsync(Ct);

    private static string NewEmail(string name) => $"{name}-{Guid.NewGuid():N}@example.test";

    /// <summary>Lleva la invitación al pasado, como si se hubiera mandado hace 38 días y durara siete: venció hace 31.</summary>
    private async Task ExpireLongAgoAsync(Guid tenantId, Guid invitationId, bool recorded = true) =>
        Assert.Equal(1L, await ScalarAsync(tenantId, $"""
            WITH moved AS (UPDATE tenant."Invitations" SET "IssuedAtUtc" = now() - interval '38 days',
                "ExpiresAtUtc" = now() - interval '31 days', "ExpiryRecordedAtUtc" = {(recorded ? "now() - interval '31 days'" : "NULL")}
                WHERE "Id" = @id RETURNING 1) SELECT count(*) FROM moved
            """, invitationId));

    private Task<object?> StatusAsync(Guid tenantId, Guid memberId) =>
        ScalarAsync(tenantId, """SELECT "Status" FROM tenant."Members" WHERE "Id" = @id""", memberId);

    private Task<object?> CountAsync(Guid tenantId, string status) => ScalarAsync(tenantId,
        $"""SELECT count(*) FROM tenant."Members" WHERE "TenantId" = @id AND "Status" = '{status}'""", tenantId);

    /// <summary>Las personas con la invitación vencida, como las lista Usuarios, con su rol de la organización y el de su empresa.</summary>
    private static async Task<IEnumerable<(Guid, Guid, Guid, Guid)>> ListExpiredAsync(HttpClient client)
    {
        var people = (await client.GetFromJsonAsync<JsonElement>("/api/users/paged?pageSize=50&state=Expired", Ct)).GetProperty("items");
        return people.EnumerateArray().Select(person =>
        {
            var company = Assert.Single(person.GetProperty("companies").EnumerateArray());
            return (person.GetProperty("memberId").GetGuid(),
                Assert.Single(person.GetProperty("roles").EnumerateArray()).GetProperty("id").GetGuid(),
                company.GetProperty("companyId").GetGuid(),
                Assert.Single(company.GetProperty("roles").EnumerateArray()).GetProperty("id").GetGuid());
        }).Order();
    }

    private static async Task<Guid> CreateRoleAsync(HttpClient client, RoleScope scope, Guid? companyId, string permission)
    {
        using var created = await AccountJourney.PostAsync(client, "/api/roles", new
        {
            name = $"Rol {Guid.NewGuid():N}",
            description = (string?)null,
            scope = scope.ToString(),
            companyId,
            permissions = new[] { permission },
        }, Ct);
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        return await created.Content.ReadFromJsonAsync<Guid>(Ct);
    }

    private static async Task<(Guid Id, string Name, uint Version)> CreateDataAsync(HttpClient client, string name)
    {
        using var created = await FormsTestData.PostIdempotentAsync(client, PersonData,
            new { name, key = (string?)null, type = nameof(FormPersonDataType.Text), catalogId = (Guid?)null });
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        var row = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return (row.GetProperty("id").GetGuid(), name, row.GetProperty("version").GetUInt32());
    }

    private static async Task<(Guid Id, string Name, uint Version)> SetDataActiveAsync(HttpClient client,
        (Guid Id, string Name, uint Version) data, bool isActive)
    {
        using var updated = await client.PutAsJsonAsync($"{PersonData}/{data.Id:D}",
            new { name = data.Name, type = nameof(FormPersonDataType.Text), catalogId = (Guid?)null, isActive, version = data.Version }, Ct);
        return data with { Version = await VersionInAsync(updated) };
    }

    /// <summary>Guarda un dato de una persona como la pestaña «Datos» de su ficha; <c>null</c> lo limpia.</summary>
    private static async Task<HttpResponseMessage> SaveValueAsync(HttpClient client, Guid memberId, Guid dataId, string? value, uint? version)
    {
        var response = await PutValueAsync(client, memberId, dataId, value, version);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return response;
    }

    private static Task<HttpResponseMessage> PutValueAsync(HttpClient client, Guid memberId, Guid dataId, string? value, uint? version) =>
        client.PutAsJsonAsync($"{PersonData}/members/{memberId:D}", new { values = new Dictionary<Guid, string?> { [dataId] = value }, version }, Ct);

    private static async Task<uint> VersionInAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("version").GetUInt32();
    }

    /// <summary>Frena a quien termina la membresía antes de que lo sepan los módulos.</summary>
    private sealed class Held(CommitHold hold, ApplicationDbContext context) : IMembershipEndParticipant
    {
        public Task OnEndedAsync(MembershipEndContext ended, CancellationToken ct) => hold.HoldAsync(context, ct);
    }

    /// <summary>La respuesta de Formularios, con lo que se le preguntó al elegir.</summary>
    private sealed class Recording(IMembershipRetentionParticipant real, ConcurrentQueue<Guid> asked) : IMembershipRetentionParticipant
    {
        public Task<IReadOnlyCollection<Guid>> ListRetainedAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken ct)
        {
            foreach (var memberId in memberIds) asked.Enqueue(memberId);
            return real.ListRetainedAsync(memberIds, ct);
        }

        public Task<bool> LockAndCheckRetainedAsync(Guid memberId, CancellationToken ct) => real.LockAndCheckRetainedAsync(memberId, ct);
    }
}
