using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// E15 · B5 (precisiones 6 y 7) con la base real: la planilla nombra a quien cargó cada respuesta por los puertos neutrales. Un
/// miembro que se fue conserva el nombre; una cuenta cuya baja empezó, un contacto sin nombre, uno de otra organización y, sin
/// WhatsApp, cualquier cliente quedan sin nombre (el front dice «Persona sin información» o «Cliente»), y nunca sale un teléfono.
/// Buscar en «Cargó» trae cuentas de todos los miembros, también los que se fueron, y clientes, solo de la organización.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class FormRecordRespondentNamesTests(ApiFactory factory)
{
    private static readonly DateTime StartUtc = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_sheet_names_who_left_and_customers_but_not_a_deleted_account_an_unnamed_or_a_foreign_contact()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Nombres");
        var (_, foreignTenant, _) = await FormsTestData.BusinessAsync(factory, "Ajena");
        await WhatsAppAttentionJourney.EnableAsync(factory, tenantId, Ct);
        await WhatsAppAttentionJourney.EnableAsync(factory, foreignTenant, Ct);
        var mark = Guid.NewGuid().ToString("N")[..8];
        var left = await AddMemberAsync(tenantId, "Lía " + mark, removed: true);
        var deleted = await AddMemberAsync(tenantId, "Darío " + mark, removed: false);
        await BeginDeletionAsync(deleted);
        var foreignMember = await AddMemberAsync(foreignTenant, "Lía ajena " + mark, removed: false);
        var contacts = await AddContactsAsync(tenantId, ["Carla " + mark, null]);
        var (carla, unnamed) = (contacts[0], contacts[1]);
        var foreignContact = (await AddContactsAsync(foreignTenant, ["Carla ajena " + mark]))[0];

        var formId = await SeedRecordsAsync(tenantId, ownerId,
        [
            (FormRespondentKind.Member, left.UserId), (FormRespondentKind.Member, deleted.UserId),
            (FormRespondentKind.Contact, carla.Id), (FormRespondentKind.Contact, unnamed.Id),
            (FormRespondentKind.Contact, foreignContact.Id),
        ]);

        using var response = await client.PostAsJsonAsync($"{FormsTestData.Forms}/{formId}/records/search", new { }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(Ct);
        using var document = JsonDocument.Parse(body);
        var names = document.RootElement.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("respondent"))
            .ToDictionary(respondent => respondent.GetProperty("id").GetGuid(),
                respondent => respondent.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null);
        Assert.Equal(5, names.Count);
        Assert.Equal("Lía " + mark, names[left.UserId]);
        Assert.Null(names[deleted.UserId]);
        Assert.Equal("Carla " + mark, names[carla.Id]);
        Assert.Null(names[unnamed.Id]);
        // Un contacto de otra organización no trae su nombre, aunque exista allá.
        Assert.Null(names[foreignContact.Id]);
        foreach (var phone in new[] { carla.Phone, unnamed.Phone, foreignContact.Phone })
            Assert.DoesNotContain(phone[^8..], body, StringComparison.Ordinal);

        // La búsqueda trae al que se fue y al cliente, y no a la cuenta dada de baja, al contacto sin nombre ni a nadie de la otra,
        // aunque sus ids lleguen entre los que cargaron.
        var found = await SearchAsync(ownerId, tenantId, mark,
        [
            (FormRespondentKind.Member, left.UserId), (FormRespondentKind.Member, deleted.UserId),
            (FormRespondentKind.Member, foreignMember.UserId), (FormRespondentKind.Contact, carla.Id),
            (FormRespondentKind.Contact, unnamed.Id), (FormRespondentKind.Contact, foreignContact.Id),
        ]);
        Assert.Equal([(FormRespondentKind.Contact, carla.Id, "Carla " + mark), (FormRespondentKind.Member, left.UserId, "Lía " + mark)],
            found.Select(match => (match.Kind, match.Id, match.Name)).OrderBy(match => match.Name, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Without_WhatsApp_a_customer_has_no_name_and_the_search_finds_only_accounts()
    {
        var (client, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Sin canal");
        var mark = Guid.NewGuid().ToString("N")[..8];
        var member = await AddMemberAsync(tenantId, "Mora " + mark, removed: false);
        var customer = (await AddContactsAsync(tenantId, ["Mora cliente " + mark]))[0];
        var formId = await SeedRecordsAsync(tenantId, ownerId,
            [(FormRespondentKind.Member, member.UserId), (FormRespondentKind.Contact, customer.Id)]);

        using var response = await client.PostAsJsonAsync($"{FormsTestData.Forms}/{formId}/records/search", new { }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var respondents = document.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("respondent")).ToArray();
        var contact = Assert.Single(respondents, respondent => respondent.GetProperty("kind").GetString() == "Contact");
        Assert.Equal(customer.Id, contact.GetProperty("id").GetGuid());
        Assert.True(!contact.TryGetProperty("name", out var name) || name.ValueKind == JsonValueKind.Null);

        var found = Assert.Single(await SearchAsync(ownerId, tenantId, mark,
            [(FormRespondentKind.Member, member.UserId), (FormRespondentKind.Contact, customer.Id)]));
        Assert.Equal((FormRespondentKind.Member, member.UserId, "Mora " + mark), (found.Kind, found.Id, found.Name));
    }

    /// <summary>
    /// «Filtros» busca en «Cargó» y en «Empresa» entre quienes cargaron: con más de cien clientes y empresas de la organización que
    /// tienen ese texto en el nombre y van antes por orden alfabético, el cliente y la empresa que cargaron aparecen igual.
    /// </summary>
    [Fact]
    public async Task Searching_who_loaded_or_their_company_finds_them_among_more_than_a_hundred_with_that_name()
    {
        var (owner, tenantId, ownerId) = await FormsTestData.BusinessAsync(factory, "Muchos González");
        using var client = owner;
        await WhatsAppAttentionJourney.EnableAsync(factory, tenantId, Ct);
        var mark = Guid.NewGuid().ToString("N")[..8];
        var customers = await AddContactsAsync(tenantId,
            [.. Enumerable.Range(0, 120).Select(index => $"Ana González {mark} {index:D3}"), $"Pedro González {mark}"]);
        var pedro = customers[^1].Id;
        var companies = await AddCompaniesAsync(tenantId,
            [.. Enumerable.Range(0, 120).Select(index => $"Agro {mark} {index:D3}"), $"Zeta {mark}"]);
        var zeta = companies[^1];
        var formId = await SeedRecordsAsync(tenantId, ownerId,
            [(FormRespondentKind.Contact, pedro), (FormRespondentKind.Member, ownerId)], companyId: zeta);

        Assert.Equal([$"Contact:{pedro:D}=Pedro González {mark}"], await SearchOptionsAsync(client, formId, "respondent", $"gonzalez {mark}"));
        Assert.Equal([$"{zeta:D}=Zeta {mark}"], await SearchOptionsAsync(client, formId, "company", mark));
    }

    private static async Task<string[]> SearchOptionsAsync(HttpClient client, Guid formId, string dimension, string search)
    {
        using var response = await client.PostAsJsonAsync($"{FormsTestData.Forms}/{formId}/records/facet-options",
            new { dimension, search, pageSize = 20 }, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, text);
        using var page = JsonDocument.Parse(text);
        return [.. page.RootElement.GetProperty("items").EnumerateArray()
            .Select(option => $"{option.GetProperty("value").GetString()}={option.GetProperty("label").GetString()}")];
    }

    /// <summary>Las empresas de la organización con esos nombres, en ese orden.</summary>
    private async Task<IReadOnlyList<Guid>> AddCompaniesAsync(Guid tenantId, IReadOnlyList<string> names)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var created = names.Select(name => Company.Create(name, null, "America/Argentina/Buenos_Aires").Value).ToArray();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var repository = services.GetRequiredService<ICompanyRepository>();
            foreach (var company in created) repository.Add(company);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return [.. created.Select(company => company.Id)];
    }

    /// <summary>Como una persona que entra como empresa: WhatsApp se decide con el acceso y la clase de la organización.</summary>
    private async Task<IReadOnlyList<FormRecordRespondentMatch>> SearchAsync(Guid ownerId, Guid tenantId, string search,
        IReadOnlyList<(FormRespondentKind Kind, Guid? Id)> respondents)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var actor = services.GetRequiredService<IExecutionActorScope>().Enter(new ExecutionActor(ownerId, Access.Business, tenantId,
            "es-AR", "America/Argentina/Buenos_Aires")
        { TenantKind = TenantKind.Business });
        return await services.GetRequiredService<FormRecordRespondentResolver>().SearchAsync(search, respondents, Ct);
    }

    /// <summary>Una cuenta con ese nombre como miembro activo, o que ya se fue de la organización.</summary>
    private async Task<(Guid UserId, Guid MemberId)> AddMemberAsync(Guid tenantId, string displayName, bool removed)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var userId = Guid.Empty;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async work =>
        {
            userId = (await services.GetRequiredService<IUserRepository>().CreateAsync(displayName, "es-AR",
                "America/Argentina/Buenos_Aires", work)).Id;
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var member = Member.Invite(userId);
        Assert.True(member.Activate(StartUtc).IsSuccess);
        if (removed) Assert.True(member.Remove().IsSuccess);
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<IMemberRepository>().Add(member);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return (userId, member.Id);
    }

    /// <summary>La baja de la cuenta empezó: el trabajo de fondo la tomó y ya no se muestra su nombre.</summary>
    private async Task BeginDeletionAsync((Guid UserId, Guid MemberId) account)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE identity."AspNetUsers" SET "DeletionLeaseId" = {Guid.CreateVersion7()},
                    "DeletionLeaseExpiresAtUtc" = {StartUtc.AddMinutes(-1)} WHERE "Id" = {account.UserId}
                """, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);
    }

    /// <summary>Los contactos de WhatsApp de la organización, con ese nombre o sin nombre; devuelve el id y el número de cada uno.</summary>
    private async Task<IReadOnlyList<(Guid Id, string Phone)>> AddContactsAsync(Guid tenantId, IReadOnlyList<string?> names)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var created = names.Select(name =>
        {
            var customer = WhatsAppCustomer.Create(PhoneNumber.Create(WhatsAppAttentionJourney.NewPhone()).Value, StartUtc);
            customer.Rename(name);
            return customer;
        }).ToArray();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var repository = services.GetRequiredService<IWhatsAppCustomerRepository>();
            foreach (var customer in created) repository.Add(customer);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return [.. created.Select(customer => (customer.Id, customer.WaId))];
    }

    /// <summary>Un formulario publicado con una pregunta y una respuesta de cada persona, en ese orden; un miembro, con esa empresa.</summary>
    private async Task<Guid> SeedRecordsAsync(Guid tenantId, Guid ownerId, IReadOnlyList<(FormRespondentKind Kind, Guid Id)> respondents,
        Guid? companyId = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var definition = FormDefinition.Create("Visita", "NOM", FormAudience.Both, "Enviar",
            [new FormDraftQuestionInput(null, FormQuestionType.ShortText, "Observación", null, false, 80, null, null, null, null, null, [])],
            []).Value;
        var state = FormDefinitionState.Create(definition.Id);
        state.LockPrefix(StartUtc);
        var version = FormVersion.Seal(definition, 1, ownerId, StartUtc).Value;
        var publication = FormPublication.Create(definition.Id, version.Id, ownerId, StartUtc);
        Assert.True(publication.BeginPreparing().IsSuccess);
        Assert.True(publication.PublishAndActivate(state, StartUtc).IsSuccess);
        var records = respondents.Select((respondent, index) =>
        {
            var submittedAtUtc = StartUtc.AddMinutes(index + 1);
            var sourceKey = $"whatsapp:{Guid.CreateVersion7():D}";
            return respondent.Kind == FormRespondentKind.Member
                ? FormRecord.CreateMember(definition.Id, version.Id, index + 1, sourceKey, "whatsapp", respondent.Id,
                    companyId is { } company ? [company] : [], submittedAtUtc, submittedAtUtc)
                : FormRecord.CreateContact(definition.Id, version.Id, index + 1, sourceKey, "whatsapp", respondent.Id, submittedAtUtc, submittedAtUtc);
        }).ToArray();
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            db.AddRange(definition, state, version, publication);
            db.AddRange(records);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return definition.Id;
    }
}
