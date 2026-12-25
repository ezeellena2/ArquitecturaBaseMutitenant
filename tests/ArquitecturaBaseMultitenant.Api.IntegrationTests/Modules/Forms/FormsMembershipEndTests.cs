using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E16 (B5, precisión 9): los valores de los datos de una persona se van con su membresía, en la UoW de quien la termina: sacarla de
/// la organización, revocar la última invitación de quien no entró (con cuenta o sin ella, también la que revoca la baja de su
/// cuenta) y la baja de la cuenta. El borrado queda
/// en la auditoría y espera a quien guarda los valores de esa persona; sin el módulo, el núcleo termina la membresía sin tocarlos.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormsMembershipEndTests(ApiFactory factory)
{
    private const string InsertValues = """
        INSERT INTO tenant."FormPersonDataValues" ("Id", "TenantId", "CreatedAtUtc", "MemberId", "Values")
        VALUES (@id, @tenant, now(), @member, @values::jsonb)
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Removing_a_person_clears_only_their_values_and_leaves_it_in_the_audit()
    {
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Sacar a alguien");
        using var client = owner;
        var ana = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Ana", Ct);
        var bruno = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Bruno", Ct);
        var anaValues = await SeedValuesAsync(tenantId, ana);
        await SeedValuesAsync(tenantId, bruno);

        await RemoveAsync(client, ana);

        Assert.False(await HasValuesAsync(tenantId, ana));
        Assert.True(await HasValuesAsync(tenantId, bruno));
        Assert.Equal(1L, await ScalarAsync(tenantId, """
            SELECT count(*) FROM tenant."AuditEntries" WHERE "EntityId" = @id AND "Action" = 'Deleted'
            """, anaValues));
    }

    [Fact]
    public async Task Revoking_the_last_invitation_of_who_did_not_enter_clears_their_values_with_an_account_or_without_one()
    {
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Revocar invitación");
        using var client = owner;
        using var invitedClient = FormsTestData.Client(factory);
        var invited = await AccountJourney.RegisterAsync(factory, invitedClient, Ct);
        var withoutAccount = await InviteAsync(client, tenantId, $"sin-cuenta-{Guid.NewGuid():N}@example.test");
        var withAccount = await InviteAsync(client, tenantId, invited.Email.Value);
        await SeedValuesAsync(tenantId, withoutAccount.MemberId);
        await SeedValuesAsync(tenantId, withAccount.MemberId);

        await RevokeAsync(client, withoutAccount.InvitationId);
        await RevokeAsync(client, withAccount.InvitationId);

        Assert.False(await HasValuesAsync(tenantId, withoutAccount.MemberId));
        Assert.False(await HasValuesAsync(tenantId, withAccount.MemberId));
        // Sin cuenta, la membresía se quita; con cuenta, queda invitada y sin invitaciones pendientes (precisión 9).
        Assert.Equal(nameof(MemberStatus.Removed), await ScalarAsync(tenantId,
            """SELECT "Status" FROM tenant."Members" WHERE "Id" = @id""", withoutAccount.MemberId));
        Assert.Equal(nameof(MemberStatus.Invited), await ScalarAsync(tenantId,
            """SELECT "Status" FROM tenant."Members" WHERE "Id" = @id""", withAccount.MemberId));
    }

    // ADR 0062: a los 30 días de vencida, la purga termina la membresía de quien no entró como al revocar la invitación.
    [Fact]
    public async Task Purging_the_expired_invitation_of_who_did_not_enter_clears_their_values_with_an_account_or_without_one()
    {
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Purgar una vencida");
        using var client = owner;
        using var invitedClient = FormsTestData.Client(factory);
        var invited = await AccountJourney.RegisterAsync(factory, invitedClient, Ct);
        var withoutAccount = await InviteAsync(client, tenantId, $"sin-cuenta-{Guid.NewGuid():N}@example.test");
        var withAccount = await InviteAsync(client, tenantId, invited.Email.Value);
        var live = await InviteAsync(client, tenantId, $"vigente-{Guid.NewGuid():N}@example.test");
        foreach (var memberId in new[] { withoutAccount.MemberId, withAccount.MemberId, live.MemberId })
            await SeedValuesAsync(tenantId, memberId);
        foreach (var invitationId in new[] { withoutAccount.InvitationId, withAccount.InvitationId })
            Assert.Equal(1L, await ScalarAsync(tenantId, """
                WITH moved AS (UPDATE tenant."Invitations" SET "IssuedAtUtc" = now() - interval '38 days',
                    "ExpiresAtUtc" = now() - interval '31 days', "ExpiryRecordedAtUtc" = now() - interval '31 days'
                    WHERE "Id" = @id RETURNING 1) SELECT count(*) FROM moved
                """, invitationId));

        await ActivatorUtilities.CreateInstance<InvitationRetentionJob>(factory.Services).RunAsync(Ct);

        Assert.False(await HasValuesAsync(tenantId, withoutAccount.MemberId));
        Assert.False(await HasValuesAsync(tenantId, withAccount.MemberId));
        Assert.True(await HasValuesAsync(tenantId, live.MemberId));
    }

    [Fact]
    public async Task Deleting_the_account_clears_the_values_only_when_the_unit_of_work_of_the_caller_commits()
    {
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Baja de la cuenta");
        owner.Dispose();
        using var leavingClient = FormsTestData.Client(factory);
        var leaving = await AccountJourney.RegisterAsync(factory, leavingClient, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, leaving.UserId, Ct);
        await SeedValuesAsync(tenantId, memberId);

        // El participante de Forms corre en el alcance de la organización del llamador, y en ningún otro.
        await RunInTenantAsync(tenantId, commit: true, async (services, ct) =>
        {
            var forms = Assert.Single(services.GetServices<IMembershipEndParticipant>());
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                forms.OnEndedAsync(new MembershipEndContext(Guid.CreateVersion7(), memberId), ct));
        });
        Assert.True(await HasValuesAsync(tenantId, memberId));

        // Si la UoW del llamador no confirma, los valores quedan: el aviso no abre otra.
        await RunInTenantAsync(tenantId, commit: false, (services, ct) => DeleteAccountAsync(services, tenantId, leaving.UserId, ct));
        Assert.True(await HasValuesAsync(tenantId, memberId));

        await RunInTenantAsync(tenantId, commit: true, (services, ct) => DeleteAccountAsync(services, tenantId, leaving.UserId, ct));
        Assert.False(await HasValuesAsync(tenantId, memberId));
        Assert.Equal(nameof(MemberStatus.Removed), await ScalarAsync(tenantId,
            """SELECT "Status" FROM tenant."Members" WHERE "Id" = @id""", memberId));
    }

    [Fact]
    public async Task Removing_a_person_waits_for_whoever_saves_their_values_and_then_clears_what_was_saved()
    {
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Sacar mientras se guarda");
        using var client = owner;
        var ana = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Ana", Ct);
        var version = await VersionOfAsync(client, ana);
        var key = FormPersonDataRepository.MemberLockKey(tenantId, ana);

        Task<HttpResponseMessage> removing;
        var (connection, transaction) = await FormsTestData.HoldLockAsync(factory, key);
        await using (connection)
        await using (transaction)
        {
            removing = client.DeleteAsync($"/api/users/{ana}?version={version}", Ct);
            await FormsTestData.WaitForLockWaitersAsync(factory, key, 1);
            Assert.False(removing.IsCompleted, "Sacar a la persona espera a quien guarda sus valores.");

            // Quien guarda todavía la ve en la organización y confirma su primera fila de valores.
            await using (var command = new NpgsqlCommand(
                "SELECT set_config('app.tenant_id', @tenant::text, true);" + InsertValues, connection, transaction))
            {
                AddValuesParameters(command, tenantId, ana);
                await command.ExecuteNonQueryAsync(Ct);
            }

            await transaction.CommitAsync(Ct);
        }

        using var removed = await removing;
        Assert.True(removed.StatusCode == HttpStatusCode.NoContent, await removed.Content.ReadAsStringAsync(Ct));
        Assert.False(await HasValuesAsync(tenantId, ana));
    }

    // La invitación es de antes de la cuenta: su miembro no está atado a ella. La baja revoca la invitación a su correo y termina
    // esa membresía como al revocar desde Usuarios: sin cuenta, se quita, y sus valores se van con ella.
    [Fact]
    public async Task Deleting_the_account_of_who_was_invited_before_having_one_clears_the_values_of_that_invitation()
    {
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, "Baja de una invitada");
        using var client = owner;
        var email = Email.Create($"invitada-{Guid.NewGuid():N}@example.test").Value;
        var invited = await InviteAsync(client, tenantId, email.Value);
        var other = await InviteAsync(client, tenantId, $"otra-{Guid.NewGuid():N}@example.test");
        await SeedValuesAsync(tenantId, invited.MemberId);
        await SeedValuesAsync(tenantId, other.MemberId);
        using var invitedClient = FormsTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, invitedClient, Ct, email);

        await RunInTenantAsync(tenantId, commit: true, (services, ct) => DeleteAccountAsync(services, tenantId, account.UserId, ct));

        Assert.False(await HasValuesAsync(tenantId, invited.MemberId));
        Assert.Equal(nameof(MemberStatus.Removed), await ScalarAsync(tenantId,
            """SELECT "Status" FROM tenant."Members" WHERE "Id" = @id""", invited.MemberId));
        Assert.Equal(nameof(InvitationStatus.Revoked), await ScalarAsync(tenantId,
            """SELECT "Status" FROM tenant."Invitations" WHERE "Id" = @id""", invited.InvitationId));
        // Otra invitada de la organización no se toca.
        Assert.True(await HasValuesAsync(tenantId, other.MemberId));
        Assert.Equal(nameof(MemberStatus.Invited), await ScalarAsync(tenantId,
            """SELECT "Status" FROM tenant."Members" WHERE "Id" = @id""", other.MemberId));
    }

    [Fact]
    public async Task Without_the_module_ending_a_membership_works_and_leaves_the_values_alone()
    {
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.RemoveAll<IMembershipEndParticipant>()));
        var (owner, tenantId, _) = await FormsTestData.BusinessAsync(factory, host, "Sin el módulo");
        using var client = owner;
        var ana = await OrganizationJourney.AddNamedMemberAsync(factory, tenantId, "Ana", Ct);
        await SeedValuesAsync(tenantId, ana);

        await RemoveAsync(client, ana);

        Assert.True(await HasValuesAsync(tenantId, ana));
    }

    private static async Task DeleteAccountAsync(IServiceProvider services, Guid tenantId, Guid userId, CancellationToken ct)
    {
        var membership = Assert.Single(services.GetServices<IAccountDeletionParticipant>(),
            candidate => candidate.GetType().Name == "MembershipDeletionParticipant");
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        await membership.ExecuteAsync(new AccountDeletionContext(userId, nowUtc, tenantId, TenantKind.Business), ct);
    }

    /// <summary>Corre en el alcance de la organización y en una UoW que confirma o descarta lo hecho, como el paso de la baja.</summary>
    private async Task RunInTenantAsync(Guid tenantId, bool commit, Func<IServiceProvider, CancellationToken, Task> work)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await work(services, ct);
            return commit ? Result.Success() : MemberErrors.NotFound;
        }, CommitPolicy.OnSuccess, Ct);
        Assert.Equal(commit, result.IsSuccess);
    }

    private async Task<(Guid InvitationId, Guid MemberId)> InviteAsync(HttpClient client, Guid tenantId, string email)
    {
        using var issued = await AccountJourney.PostAsync(client, "/api/users/invitations",
            new { email, roleIds = Array.Empty<Guid>(), companies = Array.Empty<object>() }, Ct);
        Assert.True(issued.StatusCode == HttpStatusCode.Created, await issued.Content.ReadAsStringAsync(Ct));
        var invitationId = (await issued.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("invitationId").GetGuid();
        var memberId = (Guid)(await ScalarAsync(tenantId, """SELECT "MemberId" FROM tenant."Invitations" WHERE "Id" = @id""",
            invitationId))!;
        return (invitationId, memberId);
    }

    private static async Task RevokeAsync(HttpClient client, Guid invitationId)
    {
        using var revoked = await client.DeleteAsync($"/api/users/invitations/{invitationId}", Ct);
        Assert.True(revoked.StatusCode == HttpStatusCode.NoContent, await revoked.Content.ReadAsStringAsync(Ct));
    }

    private static async Task RemoveAsync(HttpClient client, Guid memberId)
    {
        using var removed = await client.DeleteAsync($"/api/users/{memberId}?version={await VersionOfAsync(client, memberId)}", Ct);
        Assert.True(removed.StatusCode == HttpStatusCode.NoContent, await removed.Content.ReadAsStringAsync(Ct));
    }

    private static async Task<uint> VersionOfAsync(HttpClient client, Guid memberId) =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/users/{memberId}", Ct)).GetProperty("version").GetUInt32();

    // La fila de valores de una persona, escrita como la Api: con mt_app y el alcance de la organización.
    private async Task<Guid> SeedValuesAsync(Guid tenantId, Guid memberId)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);
        await using var command = new NpgsqlCommand(InsertValues, connection);
        var id = AddValuesParameters(command, tenantId, memberId);
        await command.ExecuteNonQueryAsync(Ct);
        return id;
    }

    private static Guid AddValuesParameters(NpgsqlCommand command, Guid tenantId, Guid memberId)
    {
        var id = Guid.CreateVersion7();
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("member", memberId);
        command.Parameters.AddWithValue("values", $$"""{"{{Guid.CreateVersion7():D}}": "Zona Norte"}""");
        return id;
    }

    private async Task<bool> HasValuesAsync(Guid tenantId, Guid memberId) =>
        (bool)(await ScalarAsync(tenantId,
            """SELECT EXISTS (SELECT 1 FROM tenant."FormPersonDataValues" WHERE "MemberId" = @id)""", memberId))!;

    private async Task<object?> ScalarAsync(Guid tenantId, string sql, Guid id)
    {
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteScalarAsync(Ct);
    }
}
