using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Auditing;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>
/// ADR 0062: las invitaciones aceptadas o revocadas se borran a los 30 días, salvo la última de cada destino de cada persona
/// invitada, y las que vencieron sin aceptarse, a los 30 días de vencidas, con lo mismo que al revocarlas. Una vigente nunca. Cada
/// organización se purga en su propio alcance, con <see cref="TenantJobRunner"/>, y la auditoría de la organización sigue
/// nombrando a quien no tiene nombre.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class InvitationRetentionTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Closed_invitations_are_removed_after_thirty_days_except_the_last_one_and_never_a_live_one()
    {
        using var client = factory.CreateClient();
        var nowUtc = Now();
        var (tenantId, ownerId) = await OrganizationAsync();
        var resent = Mail("reenviada");

        // Reenviada dos veces: las dos primeras se cerraron hace más de 30 días y la última sigue pendiente.
        var (member, first) = await InviteAsync(tenantId, ownerId, null, resent);
        await RevokeAsync(tenantId, first);
        var (_, second) = await InviteAsync(tenantId, ownerId, member, resent);
        await RevokeAsync(tenantId, second);
        var (_, pending) = await InviteAsync(tenantId, ownerId, member, resent);
        await MoveAsync(tenantId, first, issuedAtUtc: nowUtc.AddDays(-45), revokedAtUtc: nowUtc.AddDays(-40));
        await MoveAsync(tenantId, second, issuedAtUtc: nowUtc.AddDays(-38), revokedAtUtc: nowUtc.AddDays(-35));

        // Cerrada hace 31 días y hace 20, con otra después: la de 20 todavía no cumplió el plazo.
        var recent = Mail("plazo");
        var (recentMember, closedLongAgo) = await InviteAsync(tenantId, ownerId, null, recent);
        await RevokeAsync(tenantId, closedLongAgo);
        var (_, closedRecently) = await InviteAsync(tenantId, ownerId, recentMember, recent);
        await RevokeAsync(tenantId, closedRecently);
        var (_, accepted) = await InviteAsync(tenantId, ownerId, recentMember, recent);
        await MoveAsync(tenantId, closedLongAgo, issuedAtUtc: nowUtc.AddDays(-33), revokedAtUtc: nowUtc.AddDays(-31));
        await MoveAsync(tenantId, closedRecently, issuedAtUtc: nowUtc.AddDays(-21), revokedAtUtc: nowUtc.AddDays(-20));
        await AcceptAsync(tenantId, accepted, ownerId, nowUtc.AddDays(-19));

        // La única de su persona, cerrada hace dos meses: queda.
        var (_, onlyOne) = await InviteAsync(tenantId, ownerId, null, Mail("unica"));
        await RevokeAsync(tenantId, onlyOne);
        await MoveAsync(tenantId, onlyOne, issuedAtUtc: nowUtc.AddDays(-65), revokedAtUtc: nowUtc.AddDays(-60));

        // Vencida sin aceptar hace dos meses, con su vencimiento en la auditoría: se va, aunque sea la única de su persona.
        var (_, expired) = await InviteAsync(tenantId, ownerId, null, Mail("vencida"));
        await MoveAsync(tenantId, expired, issuedAtUtc: nowUtc.AddDays(-67), revokedAtUtc: null);

        // Se mandó hace 36 días y venció hace 29: el plazo cuenta desde que venció.
        var (_, expiredRecently) = await InviteAsync(tenantId, ownerId, null, Mail("vencida-reciente"));
        await MoveAsync(tenantId, expiredRecently, issuedAtUtc: nowUtc.AddDays(-36), revokedAtUtc: null);

        // Vencida hace dos meses, con su vencimiento todavía sin registrar en la auditoría: espera a que se registre.
        var (_, unrecordedExpired) = await InviteAsync(tenantId, ownerId, null, Mail("vencida-sin-registrar"));
        await MoveAsync(tenantId, unrecordedExpired, issuedAtUtc: nowUtc.AddDays(-67), revokedAtUtc: null, recorded: false);

        // Revocada ya vencida, con su vencimiento todavía sin registrar en la auditoría: espera a que se registre.
        var unrecorded = Mail("sin-registrar");
        var (unrecordedMember, revokedExpired) = await InviteAsync(tenantId, ownerId, null, unrecorded);
        await RevokeAsync(tenantId, revokedExpired);
        await InviteAsync(tenantId, ownerId, unrecordedMember, unrecorded);
        await MoveAsync(tenantId, revokedExpired, issuedAtUtc: nowUtc.AddDays(-50), revokedAtUtc: nowUtc.AddDays(-40));

        // El mismo destino invitado de nuevo como otra persona: la anterior es la última de la suya.
        var reused = Mail("otra-persona");
        var (_, ofTheFirstPerson) = await InviteAsync(tenantId, ownerId, null, reused);
        await RevokeAsync(tenantId, ofTheFirstPerson);
        await InviteAsync(tenantId, ownerId, null, reused);
        await MoveAsync(tenantId, ofTheFirstPerson, issuedAtUtc: nowUtc.AddDays(-45), revokedAtUtc: nowUtc.AddDays(-40));

        await PurgeAsync(tenantId);
        await PurgeAsync(tenantId);

        Assert.Equal(
            [pending, closedRecently, accepted, onlyOne, expiredRecently, unrecordedExpired, revokedExpired, ofTheFirstPerson],
            await RemainingAsync(tenantId, [first, second, pending, closedLongAgo, closedRecently, accepted, onlyOne,
                expired, expiredRecently, unrecordedExpired, revokedExpired, ofTheFirstPerson]));
    }

    /// <summary>
    /// Como al revocarla (precisión 9 de la E16): sin cuenta, la persona sale de la organización; con cuenta, queda invitada y sin
    /// ninguna pendiente; y a quien ya entró por otra invitación no le pasa nada. Todo en su propia organización.
    /// </summary>
    [Fact]
    public async Task An_invitation_that_expired_unanswered_is_purged_like_a_revocation_in_its_own_organization()
    {
        using var client = factory.CreateClient();
        var nowUtc = Now();
        var (alpha, alphaOwner) = await OrganizationAsync();
        var (beta, betaOwner) = await OrganizationAsync();
        var shared = Mail("dos-organizaciones");
        var withoutAccount = await ExpiredLongAgoAsync(alpha, alphaOwner, Member.Invite(), shared, nowUtc);
        var withAccount = await ExpiredLongAgoAsync(alpha, alphaOwner, Member.Invite(await AccountAsync()), Mail("con-cuenta"), nowUtc);
        var entered = Member.Invite(await AccountAsync());
        Assert.True(entered.Activate(nowUtc.AddDays(-35)).IsSuccess);
        var leftOver = await ExpiredLongAgoAsync(alpha, alphaOwner, entered, Mail("otro-destino"), nowUtc);
        var inBeta = await ExpiredLongAgoAsync(beta, betaOwner, Member.Invite(), shared, nowUtc);

        await PurgeAsync(alpha);

        Assert.Empty(await RemainingAsync(alpha, [withoutAccount.InvitationId, withAccount.InvitationId, leftOver.InvitationId]));
        Assert.Equal(MemberStatus.Removed, await StatusAsync(alpha, withoutAccount.MemberId));
        Assert.Equal(MemberStatus.Invited, await StatusAsync(alpha, withAccount.MemberId));
        Assert.Equal(MemberStatus.Active, await StatusAsync(alpha, leftOver.MemberId));
        Assert.Equal([inBeta.InvitationId], await RemainingAsync(beta, [inBeta.InvitationId]));
        Assert.Equal(MemberStatus.Invited, await StatusAsync(beta, inBeta.MemberId));

        await RunRetentionAsync(factory.Services);

        Assert.Empty(await RemainingAsync(beta, [inBeta.InvitationId]));
        Assert.Equal(MemberStatus.Removed, await StatusAsync(beta, inBeta.MemberId));
    }

    /// <summary>
    /// Quien tiene cuenta y nunca aceptó deja de figurar en Usuarios y en su empresa, se revoque o se purgue su última invitación. Si
    /// conservara los roles, nadie podría quitárselos: no se podrían borrar, y volver a invitarla pediría tenerlos. Reenviarla no se
    /// los saca, y volver a invitarla le da solo los de la invitación nueva.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Closing_the_last_invitation_of_someone_with_an_account_frees_the_roles_it_offered(bool purged)
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var invitedClient = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var invited = await AccountJourney.RegisterAsync(factory, invitedClient, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, $"Invitada con cuenta {purged}", Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        var companyId = await OrganizationJourney.CreateCompanyAsync(client, "Delta S.A.", Ct);
        var offered = await CreateRoleAsync("Ventas");
        var renewed = await CreateRoleAsync("Compras");
        using var issued = await OfferAsync(offered);
        var issuedId = (await issued.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("invitationId").GetGuid();
        using var resent = await SentAsync(AccountJourney.PostAsync(client, $"/api/users/invitations/{issuedId:D}/resend", new { }, Ct));
        var lastId = await resent.Content.ReadFromJsonAsync<Guid>(Ct);
        Assert.Equal([offered], await OfferedRolesAsync());

        if (purged)
        {
            await MoveAsync(tenantId, lastId, issuedAtUtc: Now().AddDays(-38), revokedAtUtc: null);
            await PurgeAsync(tenantId);
        }
        else
        {
            using var revoked = await SentAsync(client.DeleteAsync($"/api/users/invitations/{lastId:D}", Ct));
        }

        var version = (await JsonAsync($"/api/roles/{offered:D}")).GetProperty("version").GetUInt32();
        using var deleted = await SentAsync(client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/roles/{offered:D}")
        {
            Content = JsonContent.Create(new { version }),
        }, Ct));
        using var again = await OfferAsync(renewed);
        Assert.Equal([renewed], await OfferedRolesAsync());

        async Task<Guid> CreateRoleAsync(string name)
        {
            using var created = await SentAsync(AccountJourney.PostAsync(client, "/api/roles", new
            {
                name,
                description = (string?)null,
                scope = nameof(RoleScope.SpecificCompany),
                companyId,
                permissions = new[] { Permissions.Company.Members.Read },
            }, Ct));
            return await created.Content.ReadFromJsonAsync<Guid>(Ct);
        }

        Task<HttpResponseMessage> OfferAsync(Guid roleId) => SentAsync(AccountJourney.PostAsync(client, "/api/users/invitations", new
        {
            email = invited.Email.Value,
            roleIds = Array.Empty<Guid>(),
            companies = new[] { new { companyId, roleIds = new[] { roleId } } },
        }, Ct));

        // Los que tiene en su ficha de Usuarios, que la lista solo con una invitación pendiente.
        async Task<Guid[]> OfferedRolesAsync()
        {
            var person = Assert.Single((await JsonAsync("/api/users/paged?pageSize=50&state=Invited")).GetProperty("items").EnumerateArray());
            return [.. person.GetProperty("companies").EnumerateArray()
                .SelectMany(company => company.GetProperty("roles").EnumerateArray()).Select(role => role.GetProperty("id").GetGuid())];
        }

        async Task<JsonElement> JsonAsync(string path)
        {
            using var response = await SentAsync(client.GetAsync(path, Ct));
            return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        }

        static async Task<HttpResponseMessage> SentAsync(Task<HttpResponseMessage> sending)
        {
            var response = await sending;
            Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
            return response;
        }
    }

    /// <summary>
    /// Una organización creada desde Plataforma muestra al Dueño invitado por esa invitación: vencida, la conserva mientras la
    /// organización no esté cerrada, y no frena a las que vencieron después.
    /// </summary>
    [Fact]
    public async Task The_expired_invitation_of_a_pending_owner_stays_until_the_organization_is_closed()
    {
        using var client = factory.CreateClient();
        var nowUtc = Now();
        var (tenantId, inviterId) = await OrganizationAsync();
        var email = Mail("dueno-pendiente");
        var pendingOwner = await ExpiredLongAgoAsync(tenantId, inviterId, Member.Invite(), email, nowUtc.AddDays(-5));
        await using (var scope = factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                scope.ServiceProvider.GetRequiredService<IPendingTenantOwnerRepository>().Add(tenantId, pendingOwner.InvitationId, email);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        var other = await ExpiredLongAgoAsync(tenantId, inviterId, Member.Invite(), Mail("vencida-despues"), nowUtc);

        await RunRetentionAsync(factory.Services);

        Assert.Equal([pendingOwner.InvitationId], await RemainingAsync(tenantId, [pendingOwner.InvitationId, other.InvitationId]));
        Assert.Equal(MemberStatus.Invited, await StatusAsync(tenantId, pendingOwner.MemberId));

        await ChangeAsync(tenantId, tenant => tenant.Suspend());
        await RunRetentionAsync(factory.Services);
        Assert.Equal([pendingOwner.InvitationId], await RemainingAsync(tenantId, [pendingOwner.InvitationId]));

        await ChangeAsync(tenantId, tenant => tenant.Close());
        await RunRetentionAsync(factory.Services);
        Assert.Empty(await RemainingAsync(tenantId, [pendingOwner.InvitationId]));
        Assert.Equal(MemberStatus.Removed, await StatusAsync(tenantId, pendingOwner.MemberId));
        await using var check = factory.Services.CreateAsyncScope();
        Assert.False(await check.ServiceProvider.GetRequiredService<ApplicationDbContext>().PendingTenantOwners
            .AnyAsync(owner => owner.TenantId == tenantId, Ct));
    }

    /// <summary>
    /// La purga toma los mismos bloqueos que revocar y relee: si mientras espera otra transacción cierra la invitación, no toca a la
    /// persona ni lo que esa transacción dejó.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_invitation_closed_while_the_purge_waits_for_it_keeps_the_person_and_what_replaced_it(bool accepted)
    {
        using var client = factory.CreateClient();
        var nowUtc = Now();
        var (tenantId, ownerId) = await OrganizationAsync();
        var destination = Mail("en-el-medio");
        var account = await AccountAsync();
        var expired = await ExpiredLongAgoAsync(tenantId, ownerId, Member.Invite(account), destination, nowUtc);
        var lockKey = AdvisoryLockKeys.LoginCode(InvitationIdentity.ForEmail(destination));

        Task purge;
        await using (var other = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct))
        await using (var transaction = await other.BeginTransactionAsync(Ct))
        {
            await using (var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", other, transaction))
            {
                command.Parameters.AddWithValue("key", lockKey);
                await command.ExecuteNonQueryAsync(Ct);
            }

            purge = PurgeAsync(tenantId);
            await WaitForWaiterAsync(lockKey, purge);
            await using (var command = new NpgsqlCommand(accepted
                ? """
                  UPDATE tenant."Invitations" SET "Status" = 'Accepted', "AcceptedAtUtc" = "ExpiresAtUtc", "AcceptedByUserId" = @account WHERE "Id" = @id;
                  UPDATE tenant."Members" SET "Status" = 'Active', "JoinedAtUtc" = now() WHERE "Id" = @member
                  """
                : """UPDATE tenant."Invitations" SET "Status" = 'Revoked', "RevokedAtUtc" = now() WHERE "Id" = @id""", other, transaction))
            {
                command.Parameters.AddWithValue("id", expired.InvitationId);
                if (accepted) command.Parameters.AddWithValue("account", account);
                if (accepted) command.Parameters.AddWithValue("member", expired.MemberId);
                await command.ExecuteNonQueryAsync(Ct);
            }

            await transaction.CommitAsync(Ct);
        }

        await purge;

        Assert.Equal([expired.InvitationId], await RemainingAsync(tenantId, [expired.InvitationId]));
        Assert.Equal(accepted ? MemberStatus.Active : MemberStatus.Invited, await StatusAsync(tenantId, expired.MemberId));
    }

    /// <summary>
    /// A cada módulo se le pregunta dos veces a quién conservar: al elegir, por el lote, y con los bloqueos tomados, por la persona,
    /// porque le pudo guardar algo en el medio. Con cualquiera de los dos la persona se queda, y la que sigue sale igual.
    /// </summary>
    [Fact]
    public async Task Whoever_a_module_keeps_stays_whether_it_says_so_when_choosing_or_with_the_locks_taken()
    {
        var module = new KeepingModule();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IMembershipRetentionParticipant>(module)));
        using var client = host.CreateClient();
        var nowUtc = Now();
        var (tenantId, ownerId) = await OrganizationAsync();
        var chosen = await ExpiredLongAgoAsync(tenantId, ownerId, Member.Invite(), Mail("al-elegir"), nowUtc.AddMinutes(-3));
        var late = await ExpiredLongAgoAsync(tenantId, ownerId, Member.Invite(), Mail("en-el-medio"), nowUtc.AddMinutes(-2));
        var free = await ExpiredLongAgoAsync(tenantId, ownerId, Member.Invite(), Mail("sin-nada"), nowUtc.AddMinutes(-1));
        module.KeptWhenChoosing = chosen.MemberId;
        module.KeptWithTheLock = late.MemberId;

        await RunRetentionAsync(host.Services);

        Assert.Equal([chosen.InvitationId, late.InvitationId],
            await RemainingAsync(tenantId, [chosen.InvitationId, late.InvitationId, free.InvitationId]));
        Assert.Equal(MemberStatus.Invited, await StatusAsync(tenantId, chosen.MemberId));
        Assert.Equal(MemberStatus.Invited, await StatusAsync(tenantId, late.MemberId));
        Assert.Equal(MemberStatus.Removed, await StatusAsync(tenantId, free.MemberId));
        Assert.Equal([late.MemberId, free.MemberId], module.Checked.Where(new[] { chosen.MemberId, late.MemberId, free.MemberId }.Contains));
    }

    /// <summary>
    /// Dos purgas a la vez: la segunda llega a la misma invitación con la primera todavía sin confirmar, la espera y ya no la
    /// encuentra. Cada invitación la borra una sola, y cada membresía termina una vez.
    /// </summary>
    [Fact]
    public async Task Two_purges_at_once_end_each_membership_once()
    {
        var tenantId = Guid.Empty;
        var hold = new CommitHold(context => context.ChangeTracker.Entries<AuditEntry>().Any(entry => entry.Entity.TenantId == tenantId));
        await using var host = factory.WithWebHostBuilder(hold.Install);
        using var client = host.CreateClient();
        var nowUtc = Now();
        (tenantId, var ownerId) = await OrganizationAsync();
        var expired = new List<(Guid MemberId, Guid InvitationId)>();
        for (var index = 0; index < 4; index++)
            expired.Add(await ExpiredLongAgoAsync(tenantId, ownerId, Member.Invite(), Mail("a-la-vez"), nowUtc.AddMinutes(-index)));

        var (first, second) = await hold.RaceAsync(host.Services, () => PurgeExpiredAsync(host.Services, tenantId),
            () => PurgeExpiredAsync(host.Services, tenantId), Ct);

        Assert.True(hold.SecondWaited, "La segunda purga no esperó a la primera.");
        Assert.Equal(expired.Count, await first + await second);
        Assert.Empty(await RemainingAsync(tenantId, [.. expired.Select(row => row.InvitationId)]));
        foreach (var (memberId, _) in expired)
        {
            Assert.Equal(MemberStatus.Removed, await StatusAsync(tenantId, memberId));
            Assert.Equal(1, await CountEntriesAsync(tenantId, nameof(Member), memberId, "Removed"));
        }
    }

    /// <summary>
    /// Dos corridas a la vez del registro: la segunda llega con la primera todavía sin confirmar, y cada vencimiento queda una vez.
    /// </summary>
    [Fact]
    public async Task Two_runs_at_once_record_each_expiry_once()
    {
        var tenantId = Guid.Empty;
        var hold = new CommitHold(context => context.ChangeTracker.Entries<AuditEntry>().Any(entry => entry.Entity.TenantId == tenantId));
        await using var host = factory.WithWebHostBuilder(hold.Install);
        using var client = host.CreateClient();
        var nowUtc = Now();
        (tenantId, var ownerId) = await OrganizationAsync();
        var invitationIds = new List<Guid>();
        for (var index = 0; index < 3; index++)
        {
            var (_, invitationId) = await InviteAsync(tenantId, ownerId, null, Mail("a-la-vez"));
            await MoveAsync(tenantId, invitationId, issuedAtUtc: nowUtc.AddDays(-8), revokedAtUtc: null, recorded: false);
            invitationIds.Add(invitationId);
        }

        var (first, second) = await hold.RaceAsync(host.Services, () => RunExpiryAsync(host.Services), () => RunExpiryAsync(host.Services), Ct);

        Assert.True(await first && await second);
        foreach (var invitationId in invitationIds)
            Assert.Equal(1, await CountEntriesAsync(tenantId, nameof(Invitation), invitationId, AuditChangeKeys.ExpiredInvitationStatus));
    }

    /// <summary>
    /// Aceptar toma el bloqueo de la invitación y confirma al final: si el registro del vencimiento llega en el medio, no la da por
    /// vencida. Queda para la vuelta siguiente.
    /// </summary>
    [Fact]
    public async Task An_invitation_somebody_is_closing_right_now_is_not_recorded_as_expired()
    {
        using var client = factory.CreateClient();
        var nowUtc = Now();
        var (tenantId, ownerId) = await OrganizationAsync();
        var (_, busy) = await InviteAsync(tenantId, ownerId, null, Mail("aceptando"));
        await MoveAsync(tenantId, busy, issuedAtUtc: nowUtc.AddDays(-8), revokedAtUtc: null, recorded: false);
        var (_, free) = await InviteAsync(tenantId, ownerId, null, Mail("libre"));
        await MoveAsync(tenantId, free, issuedAtUtc: nowUtc.AddDays(-8), revokedAtUtc: null, recorded: false);

        await using (var other = new NpgsqlConnection(factory.RuntimeConnectionString))
        {
            await other.OpenAsync(Ct);
            await using var transaction = await other.BeginTransactionAsync(Ct);
            await using var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", other, transaction);
            command.Parameters.AddWithValue("key", AdvisoryLockKeys.For(tenantId, "invitation", busy));
            await command.ExecuteNonQueryAsync(Ct);

            await RunExpiryAsync(factory.Services);

            Assert.Equal(0, await CountEntriesAsync(tenantId, nameof(Invitation), busy, AuditChangeKeys.ExpiredInvitationStatus));
            Assert.Equal(1, await CountEntriesAsync(tenantId, nameof(Invitation), free, AuditChangeKeys.ExpiredInvitationStatus));
        }

        await RunExpiryAsync(factory.Services);
        Assert.Equal(1, await CountEntriesAsync(tenantId, nameof(Invitation), busy, AuditChangeKeys.ExpiredInvitationStatus));
    }

    [Fact]
    public async Task Each_organization_is_purged_in_its_own_scope()
    {
        using var client = factory.CreateClient();
        var nowUtc = Now();
        var (alpha, alphaOwner) = await OrganizationAsync();
        var (beta, betaOwner) = await OrganizationAsync();
        var shared = Mail("dos-organizaciones");
        var alphaOld = await ClosedThenPendingAsync(alpha, alphaOwner, shared, nowUtc);
        var betaOld = await ClosedThenPendingAsync(beta, betaOwner, shared, nowUtc);

        await PurgeAsync(alpha);

        Assert.Empty(await RemainingAsync(alpha, [alphaOld]));
        Assert.Equal([betaOld], await RemainingAsync(beta, [betaOld]));

        // El trabajo de fondo recorre las organizaciones, cada una en su alcance.
        await ActivatorUtilities.CreateInstance<InvitationRetentionJob>(factory.Services).RunAsync(Ct);

        Assert.Empty(await RemainingAsync(beta, [betaOld]));
    }

    [Fact]
    public async Task The_organization_audit_still_names_whoever_was_invited_after_the_purge()
    {
        using var client = factory.CreateClient();
        var nowUtc = Now();
        var (tenantId, ownerId) = await OrganizationAsync();
        var destination = Mail("auditoria");
        var (member, first) = await InviteAsync(tenantId, ownerId, null, destination);
        await RevokeAsync(tenantId, first);
        var (_, last) = await InviteAsync(tenantId, ownerId, member, destination);
        await MoveAsync(tenantId, first, issuedAtUtc: nowUtc.AddDays(-45), revokedAtUtc: nowUtc.AddDays(-40));
        var named = await AffectedNamesAsync(tenantId, first);

        await PurgeAsync(tenantId);

        Assert.Empty(await RemainingAsync(tenantId, [first]));
        Assert.Equal([last], await RemainingAsync(tenantId, [last]));
        // «Invitó a …» y «Revocó la invitación a …» siguen nombrando a la persona por el correo de su invitación.
        var afterPurge = await AffectedNamesAsync(tenantId, first);
        Assert.Equal(2, afterPurge.Count);
        Assert.Equal(named, afterPurge);
        Assert.All(afterPurge, name => Assert.False(string.IsNullOrWhiteSpace(name)));
    }

    [Fact]
    public async Task A_batch_of_invitations_is_filled_with_removable_rows_so_kept_ones_do_not_hold_back_the_rest()
    {
        using var client = factory.CreateClient();
        var nowUtc = Now();
        var (tenantId, ownerId) = await OrganizationAsync();
        // Tres cerradas más viejas que son la única de su destino: se conservan y quedan primeras en el recorrido.
        for (var index = 0; index < 3; index++)
        {
            var (_, only) = await InviteAsync(tenantId, ownerId, null, Mail("unica"));
            await RevokeAsync(tenantId, only);
            await MoveAsync(tenantId, only, issuedAtUtc: nowUtc.AddDays(-90 + index), revokedAtUtc: nowUtc.AddDays(-80));
        }

        var removable = await ClosedThenPendingAsync(tenantId, ownerId, Mail("repetida"), nowUtc);

        await using var scope = factory.Services.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var removed = 0;
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            removed = (await scope.ServiceProvider.GetRequiredService<IInvitationRetentionRepository>()
                .DeleteClosedAsync(nowUtc.AddDays(-30), after: null, limit: 2, ct)).Removed;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        Assert.Equal(1, removed);
        Assert.Empty(await RemainingAsync(tenantId, [removable]));
    }

    private async Task<Guid> ClosedThenPendingAsync(Guid tenantId, Guid ownerId, Email destination, DateTime nowUtc)
    {
        var (member, closed) = await InviteAsync(tenantId, ownerId, null, destination);
        await RevokeAsync(tenantId, closed);
        await InviteAsync(tenantId, ownerId, member, destination);
        await MoveAsync(tenantId, closed, issuedAtUtc: nowUtc.AddDays(-45), revokedAtUtc: nowUtc.AddDays(-40));
        return closed;
    }

    private Task PurgeAsync(Guid tenantId) => factory.Services.GetRequiredService<TenantJobRunner>().RunAsync([tenantId],
        ActivatorUtilities.CreateInstance<InvitationRetentionJob>(factory.Services).PurgeOrganizationAsync, Ct);

    /// <summary>Las vencidas de la organización, de a una como el trabajo, y cuántas borró esta purga.</summary>
    private static async Task<int> PurgeExpiredAsync(IServiceProvider services, Guid tenantId)
    {
        var removed = 0;
        RetentionCursor? after = null;
        do
        {
            var page = await InScopeAsync(retention => retention.ListExpiredAsync(after, Ct));
            foreach (var expired in page.Items)
                if (await InScopeAsync(retention => retention.PurgeExpiredAsync(expired, Ct))) removed++;
            after = page.Next;
        }
        while (after is not null);
        return removed;

        async Task<T> InScopeAsync<T>(Func<IInvitationRetentionService, Task<Result<T>>> step)
        {
            await using var scope = services.CreateAsyncScope();
            using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var result = await step(scope.ServiceProvider.GetRequiredService<IInvitationRetentionService>());
            Assert.True(result.IsSuccess);
            return result.Value;
        }
    }

    /// <summary>Un módulo que conserva a una persona al elegir y a otra recién con los bloqueos tomados.</summary>
    private sealed class KeepingModule : IMembershipRetentionParticipant
    {
        public Guid KeptWhenChoosing { get; set; }

        public Guid KeptWithTheLock { get; set; }

        public ConcurrentQueue<Guid> Checked { get; } = new();

        public Task<IReadOnlyCollection<Guid>> ListRetainedAsync(IReadOnlyCollection<Guid> memberIds, CancellationToken ct) =>
            Task.FromResult<IReadOnlyCollection<Guid>>([.. memberIds.Where(memberId => memberId == KeptWhenChoosing)]);

        public Task<bool> LockAndCheckRetainedAsync(Guid memberId, CancellationToken ct)
        {
            Checked.Enqueue(memberId);
            return Task.FromResult(memberId == KeptWithTheLock);
        }
    }

    private static async Task RunRetentionAsync(IServiceProvider services) =>
        await ActivatorUtilities.CreateInstance<InvitationRetentionJob>(services).RunAsync(Ct);

    private static async Task<bool> RunExpiryAsync(IServiceProvider services)
    {
        await ActivatorUtilities.CreateInstance<InvitationExpiryJob>(services).RunAsync(Ct);
        return true;
    }

    /// <summary>Una invitación de esa persona que venció sin aceptarse hace 31 días, con su vencimiento ya en la auditoría.</summary>
    private async Task<(Guid MemberId, Guid InvitationId)> ExpiredLongAgoAsync(Guid tenantId, Guid inviterId, Member member,
        Email destination, DateTime nowUtc)
    {
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                scope.ServiceProvider.GetRequiredService<IMemberRepository>().Add(member);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        var (memberId, invitationId) = await InviteAsync(tenantId, inviterId, member.Id, destination);
        await MoveAsync(tenantId, invitationId, issuedAtUtc: nowUtc.AddDays(-38), revokedAtUtc: null);
        return (memberId, invitationId);
    }

    private async Task<Guid> AccountAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userId = Guid.Empty;
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            userId = (await scope.ServiceProvider.GetRequiredService<IUserRepository>().CreateAsync("Invitada", "es-AR",
                "America/Argentina/Buenos_Aires", ct)).Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        return userId;
    }

    private async Task<MemberStatus> StatusAsync(Guid tenantId, Guid memberId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Members.AsNoTracking()
            .Where(member => member.Id == memberId).Select(member => member.Status).SingleAsync(Ct);
    }

    private async Task ChangeAsync(Guid tenantId, Func<Tenant, Result> change)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        using var tenantScope = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var result = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            change((await scope.ServiceProvider.GetRequiredService<ITenantRepository>().GetByIdAsync(tenantId, ct))!),
            CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }

    /// <summary>Cuántas entradas de esa fila dicen que pasó a ese estado: «Removed» en un miembro, «Expired» en una invitación.</summary>
    private async Task<long> CountEntriesAsync(Guid tenantId, string entityType, Guid entityId, string status)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);
        await using var command = new NpgsqlCommand("""
            SELECT count(*) FROM tenant."AuditEntries" WHERE "EntityType" = @type AND "EntityId" = @id
              AND "Changes" -> 'Status' ->> 'new' IN (@status, @number)
            """, connection);
        command.Parameters.AddWithValue("type", entityType);
        command.Parameters.AddWithValue("id", entityId);
        command.Parameters.AddWithValue("status", status);
        // El interceptor serializa un enum por su número.
        command.Parameters.AddWithValue("number", status == nameof(MemberStatus.Removed)
            ? ((int)MemberStatus.Removed).ToString(CultureInfo.InvariantCulture) : status);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    /// <summary>Espera a que otra sesión de esta base quede esperando ese lock, o corta si lo que tenía que esperarlo ya terminó.</summary>
    private async Task WaitForWaiterAsync(string key, Task waiter)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            Assert.False(waiter.IsCompleted, "The purge finished without waiting for the locks of the destination.");
            await using var command = new NpgsqlCommand("""
                SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted
                AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
                AND ((classid::bigint << 32) | objid::bigint) = hashtextextended(@key, 0)
                """, connection);
            command.Parameters.AddWithValue("key", key);
            if ((long)(await command.ExecuteScalarAsync(deadline.Token))! > 0) return;
            await Task.Delay(50, deadline.Token);
        }
    }

    private DateTime Now() => factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

    private static Email Mail(string name) => Email.Create($"{name}-{Guid.NewGuid():N}@example.test").Value;

    private async Task<(Guid TenantId, Guid OwnerId)> OrganizationAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var ownerId = Guid.Empty;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async work =>
        {
            ownerId = (await services.GetRequiredService<IUserRepository>().CreateAsync("Dueña", "es-AR",
                "America/Argentina/Buenos_Aires", work)).Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, new AccountJourney(ownerId, Mail("duena")),
            $"Retención {Guid.NewGuid():N}", Ct);
        return (tenantId, ownerId);
    }

    /// <summary>Invita a una persona nueva o a <paramref name="memberId"/>, como Usuarios: el miembro y su invitación juntos.</summary>
    private async Task<(Guid MemberId, Guid InvitationId)> InviteAsync(Guid tenantId, Guid inviterId, Guid? memberId,
        Email destination)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var invitationId = Guid.Empty;
        var invitedMemberId = memberId ?? Guid.Empty;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var members = services.GetRequiredService<IMemberRepository>();
            var member = memberId is { } id ? await members.GetByIdAsync(id, ct) : null;
            if (member is null)
            {
                member = Member.Invite();
                members.Add(member);
            }

            var invitation = Invitation.Issue(member.Id, inviterId, InvitationIdentity.ForEmail(destination),
                InvitationChannel.Email, $"hash-{Guid.NewGuid():N}", Now(), TimeSpan.FromDays(7));
            services.GetRequiredService<IInvitationRepository>().Add(invitation);
            invitedMemberId = member.Id;
            invitationId = invitation.Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        return (invitedMemberId, invitationId);
    }

    private Task RevokeAsync(Guid tenantId, Guid invitationId) => ChangeAsync(tenantId, invitationId,
        invitation => invitation.Revoke(Now()));

    private async Task ChangeAsync(Guid tenantId, Guid invitationId, Func<Invitation, Result> change)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            change((await services.GetRequiredService<IInvitationRepository>().GetByIdAsync(invitationId, ct))!),
            CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }

    /// <summary>Lleva la invitación al pasado, como si hubiera pasado el tiempo: vive siete días desde que se mandó.</summary>
    private async Task MoveAsync(Guid tenantId, Guid invitationId, DateTime issuedAtUtc, DateTime? revokedAtUtc, bool recorded = true)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var expiresAtUtc = issuedAtUtc.AddDays(7);
        // Vencida pendiente: su vencimiento ya quedó en la auditoría, como lo deja InvitationExpiryJob, salvo que la prueba lo pida.
        DateTime? recordedAtUtc = revokedAtUtc is null && recorded ? expiresAtUtc.AddHours(1) : null;
        Assert.Equal(1, await services.GetRequiredService<ApplicationDbContext>().Invitations
            .Where(invitation => invitation.Id == invitationId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(invitation => invitation.IssuedAtUtc, issuedAtUtc)
                .SetProperty(invitation => invitation.ExpiresAtUtc, expiresAtUtc)
                .SetProperty(invitation => invitation.RevokedAtUtc, revokedAtUtc)
                .SetProperty(invitation => invitation.ExpiryRecordedAtUtc, recordedAtUtc), Ct));
    }

    private async Task AcceptAsync(Guid tenantId, Guid invitationId, Guid userId, DateTime acceptedAtUtc)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        Assert.Equal(1, await services.GetRequiredService<ApplicationDbContext>().Invitations
            .Where(invitation => invitation.Id == invitationId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(invitation => invitation.Status, InvitationStatus.Accepted)
                .SetProperty(invitation => invitation.AcceptedByUserId, userId)
                .SetProperty(invitation => invitation.AcceptedAtUtc, acceptedAtUtc)
                .SetProperty(invitation => invitation.IssuedAtUtc, acceptedAtUtc.AddDays(-1))
                .SetProperty(invitation => invitation.ExpiresAtUtc, acceptedAtUtc.AddDays(6)), Ct));
    }

    /// <summary>Cuáles de esas invitaciones siguen, en el orden pedido.</summary>
    private async Task<Guid[]> RemainingAsync(Guid tenantId, Guid[] invitationIds)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var remaining = await services.GetRequiredService<ApplicationDbContext>().Invitations.AsNoTracking()
            .Where(invitation => invitationIds.Contains(invitation.Id)).Select(invitation => invitation.Id)
            .ToArrayAsync(Ct);
        return [.. invitationIds.Where(remaining.Contains)];
    }

    /// <summary>A quién nombra cada entrada de la auditoría de esa invitación, de la más vieja a la más nueva.</summary>
    private async Task<List<string?>> AffectedNamesAsync(Guid tenantId, Guid invitationId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var page = await services.GetRequiredService<IOrganizationAuditReader>().ListAsync(
            new ListOrganizationAuditRequest { Period = "all", Limit = CursorRequest.MaxLimit },
            null, null, Ct);
        return [.. page.Items.Where(row => row.EntityType == nameof(Invitation) && row.EntityId == invitationId)
            .OrderBy(row => row.Action == AuditAction.Created ? 0 : 1).Select(row => row.AffectedDisplayName)];
    }
}
