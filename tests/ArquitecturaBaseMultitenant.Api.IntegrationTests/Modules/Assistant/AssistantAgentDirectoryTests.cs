using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

[Collection(ApiTestGroup.Name)]
public sealed class AssistantAgentDirectoryTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_agent_copies_the_primary_configuration_shares_knowledge_and_can_be_reactivated()
    {
        var tenant = await OrganizationAsync("Varios asistentes");
        using var scope = Enter(tenant);
        var reader = scope.ServiceProvider.GetRequiredService<IConversationAgentReader>();
        var settings = scope.ServiceProvider.GetRequiredService<IConversationAgentSettings>();
        var empty = (await reader.GetAsync(Ct)).Value;
        Assert.Null(empty.Identity);
        Assert.Empty((await reader.ListAsync(new(), Ct)).Value.Items);
        var day = new ConversationKnowledgeDay(ConversationBusinessDayState.Unknown, []);
        var knowledge = new ConversationAgentKnowledge(new("Delta", "Taller"),
            new(ConversationBusinessLocationKind.Unknown, null, null, null), new([day, day, day, day, day, day, day], []), null, null, []);
        var cases = new[] { new ConversationAgentCase(Guid.NewGuid(), "Horario", "Cuando pregunta el horario",
            ConversationCaseAudience.Both, ConversationInputKind.Text, new(ConversationActionKind.AnswerFromKnowledge, null, null, null), 0, true) };
        var profile = new ConversationAgentProfile("Delta", "Taller", "Corto", "Soporte", "", "", "");
        var limits = empty.Limits with { Customers = empty.Limits.Customers with { ReofferDeclinedAfterDays = 7 } };
        var initialized = await settings.SaveAsync(empty with { Profile = profile, Cases = cases, Knowledge = knowledge, Limits = limits }, Ct);
        Assert.True(initialized.IsSuccess, initialized.Error.Code);

        var primary = (await reader.GetAsync(Ct)).Value;
        var primaryId = Assert.IsType<ConversationAgentIdentity>(primary.Identity).Id;
        var created = (await settings.CreateAsync("  Café  ", Ct)).Value;
        var detail = (await reader.GetAsync(created.Id, Ct)).Value;
        Assert.Equal(profile with { Name = "Café" }, detail.Profile);
        Assert.Equal(primary.Cases, detail.Cases);
        Assert.Equal(cases[0].Id, Assert.Single(detail.Cases, item => item.IsFallback != true).Id);
        Assert.True(detail.Cases[^1].IsFallback);
        Assert.Equal(limits, detail.Limits);
        Assert.Equal(primary.KnowledgeVersion, detail.KnowledgeVersion);
        Assert.Equal(primary.Knowledge!.Business, detail.Knowledge!.Business);
        Assert.Equal(ConversationAgentErrors.NameDuplicateCode, (await settings.CreateAsync("CAFE\u0301", Ct)).Error.Code);
        Assert.Equal(ConversationAgentErrors.PrimaryRequiredCode, (await settings.SetActiveAsync(primaryId, false, primary.Version, Ct)).Error.Code);

        var deactivated = (await settings.SetActiveAsync(created.Id, false, detail.Version, Ct)).Value;
        Assert.False((await reader.GetAsync(created.Id, Ct)).Value.Identity!.IsActive);
        Assert.Equal(ConversationAgentErrors.NotFoundCode, (await reader.GetRuntimeAsync(created.Id, Ct)).Error.Code);
        Assert.Equal(ConversationAgentErrors.NotFoundCode,
            (await settings.TestAsync(created.Id, new(["Hola"], StructuredConversationInbox.Customers), Ct)).Error.Code);
        Assert.Equal(RequestErrors.ConcurrencyConflict.Code, (await settings.SetActiveAsync(created.Id, true, detail.Version, Ct)).Error.Code);
        var current = (await reader.ListAsync(new(), Ct)).Value.Items;
        Assert.Equal([primaryId, created.Id], current.Select(item => item.Id));
        Assert.Equal(created.Id, Assert.Single((await reader.ListAsync(new() { Status = ConversationAgentStatus.Inactive }, Ct)).Value.Items).Id);
        Assert.Equal(new ConversationAgentFilterCounts(1, 0, 1), (await reader.CountAsync("cafe", Ct)).Value);
        Assert.True((await settings.SetActiveAsync(created.Id, true, deactivated.Version, Ct)).IsSuccess);
        var reactivated = (await reader.GetRuntimeAsync(created.Id, Ct)).Value;
        Assert.Equal(detail.Profile, reactivated.Profile);
        Assert.Equal(detail.Limits, reactivated.Limits);
    }

    [Fact]
    public async Task Parallel_creates_use_the_canonical_name_once_and_the_other_tenant_cannot_read_the_id()
    {
        var tenant = await OrganizationAsync("Directorio de asistentes");
        var other = await OrganizationAsync("Otro directorio de asistentes");
        var outcomes = await Task.WhenAll(CreateAsync("Crédito"), CreateAsync(" CRE\u0301DITO "));
        var winner = Assert.Single(outcomes, result => result.IsSuccess).Value;
        Assert.Equal(ConversationAgentErrors.NameDuplicateCode, Assert.Single(outcomes, result => result.IsFailure).Error.Code);
        using var outside = Enter(other);
        var reader = outside.ServiceProvider.GetRequiredService<IConversationAgentReader>();
        Assert.Empty(await reader.ReadIdentitiesAsync([winner.Id], Ct));
        Assert.Equal(ConversationAgentErrors.NotFoundCode, (await reader.GetAsync(winner.Id, Ct)).Error.Code);
        Assert.Null((await reader.GetAsync(Ct)).Value.Identity);

        async Task<Result<ConversationAgentIdentity>> CreateAsync(string name)
        {
            using var scope = Enter(tenant);
            return await scope.ServiceProvider.GetRequiredService<IConversationAgentSettings>().CreateAsync(name, Ct);
        }
    }

    [Fact]
    public async Task Names_are_organization_names_with_inner_spaces_collapsed_when_created_and_edited()
    {
        var tenant = await OrganizationAsync("Nombres de asistentes");
        using var scope = Enter(tenant);
        var reader = scope.ServiceProvider.GetRequiredService<IConversationAgentReader>();
        var settings = scope.ServiceProvider.GetRequiredService<IConversationAgentSettings>();

        var created = (await settings.CreateAsync(" Delta   Ventas ", Ct)).Value;
        Assert.Equal("Delta Ventas", created.Name);
        Assert.Equal(ConversationAgentErrors.NameDuplicateCode, (await settings.CreateAsync("delta \t VENTAS", Ct)).Error.Code);
        Assert.True((await settings.CreateAsync(new string('n', TextLimits.OrganizationName), Ct)).IsSuccess);
        var tooLong = await settings.CreateAsync(new string('m', TextLimits.OrganizationName + 1), Ct);
        Assert.Contains("name", Assert.IsType<ValidationError>(tooLong.Error).Errors.Keys);

        var detail = (await reader.GetAsync(created.Id, Ct)).Value;
        var renamed = await settings.SaveAsync(created.Id,
            detail with { Profile = new ConversationAgentProfile("Delta    Norte", "Taller", "", "", "", "", "") }, Ct);
        Assert.True(renamed.IsSuccess, renamed.Error.Code);
        Assert.Equal("Delta Norte", (await reader.GetAsync(created.Id, Ct)).Value.Identity!.Name);
        Assert.Equal(ConversationAgentErrors.NameDuplicateCode, (await settings.CreateAsync("Delta  Norte", Ct)).Error.Code);
    }

    [Fact]
    public async Task A_primary_without_its_stored_key_keeps_its_version_and_its_name_when_another_assistant_is_created()
    {
        var tenant = await OrganizationAsync("Principal sin clave");
        using (var setup = Enter(tenant))
        {
            var empty = (await setup.ServiceProvider.GetRequiredService<IConversationAgentReader>().GetAsync(Ct)).Value;
            var profile = new ConversationAgentProfile("Delta", "Taller", "", "", "", "", "");
            Assert.True((await setup.ServiceProvider.GetRequiredService<IConversationAgentSettings>()
                .SaveAsync(empty with { Profile = profile }, Ct)).IsSuccess);
        }
        // Como quedó un principal de E23 después de la migración que agregó la clave.
        await using (var admin = new NpgsqlConnection(factory.AdminConnectionString))
        {
            await admin.OpenAsync(Ct);
            await using var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", admin);
            enter.Parameters.AddWithValue("tenant", tenant.ToString());
            await enter.ExecuteNonQueryAsync(Ct);
            await using var clear = new NpgsqlCommand("""UPDATE tenant."AssistantAgents" SET "NormalizedName" = NULL WHERE "IsPrimary" """, admin);
            Assert.Equal(1, await clear.ExecuteNonQueryAsync(Ct));
        }
        using var scope = Enter(tenant);
        var reader = scope.ServiceProvider.GetRequiredService<IConversationAgentReader>();
        var settings = scope.ServiceProvider.GetRequiredService<IConversationAgentSettings>();
        var before = (await reader.GetAsync(Ct)).Value.Version;

        Assert.True((await settings.CreateAsync("Ventas", Ct)).IsSuccess);
        Assert.Equal(ConversationAgentErrors.NameDuplicateCode, (await settings.CreateAsync(" DELTA ", Ct)).Error.Code);

        var primary = (await reader.GetAsync(Ct)).Value;
        Assert.Equal(before, primary.Version);
        Assert.Equal("Delta", primary.Identity!.Name);
    }

    private async Task<Guid> OrganizationAsync(string name)
    {
        using var client = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        return await OrganizationJourney.StageAsync(factory, owner, name, Ct);
    }

    private IServiceScope Enter(Guid tenantId)
    {
        var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        return scope;
    }
}
