using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

public sealed partial class AssistantDynamicAuthorizationTests
{
    [Fact]
    public async Task Revoked_company_in_an_older_question_does_not_hide_newer_choices_on_the_same_page()
    {
        var member = await BusinessActorAsync(Permissions.Roles.Read);
        var companies = new[] { "Delta Norte", "Delta Sur", "Delta Oeste" }
            .Select(name => Company.Create(name, null, "America/Argentina/Buenos_Aires").Value).ToArray();
        var roles = companies.Select(company => Role.Create("Rol " + company.Name, null, RoleScope.SpecificCompany,
            company.Id, [Permissions.Company.Members.Read]).Value).ToArray();
        using (var setup = factory.Services.CreateScope())
        {
            var services = setup.ServiceProvider;
            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(member.TenantId, TenantKind.Business);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                foreach (var (index, company) in companies.Index())
                    db.AddRange(company, roles[index], CompanyMembership.Create(company.Id, member.MemberId).Value,
                        RoleAssignment.Assign(member.MemberId, roles[index].Id, roles[index].Scope, company.Id, company.Id).Value);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<ICurrentUser>(new Actor(member.UserId, Access.Business)))));
        using var scope = host.Services.CreateScope();
        var provider = scope.ServiceProvider;
        provider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(member.TenantId, TenantKind.Business);
        await AssistantExecutionActorTests.AcceptNoticeAsync(provider);
        var history = provider.GetRequiredService<AssistantConversationPolicy>();
        var old = new AssistantMessageResponse(Guid.NewGuid(), AssistantMessageRole.Assistant, "¿De cuál?",
            AssistantMessageStatus.Complete, provider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, 1, [], [], null)
        {
            ChoiceQuery = "org_company_members@1",
            ChoiceOrigin = new AssistantChoiceOrigin(Guid.NewGuid(), Args(new { page = 1, pageSize = 10 })),
            Choices = companies.Select(company => new AssistantMessageChoiceResponse(company.Id.ToString("D"), company.Name)).ToArray(),
        };
        var before = await history.FilterHistoryLinksAsync([old], Ct);
        Assert.Equal(old.Choices, Assert.Single(before.Value).Choices);
        var selection = new AssistantMessageChoiceInput(old.Id, companies[2].Id);
        Assert.True((await AssistantCompanyChoicePolicy.ResolveAsync(history, old, selection, Ct)).IsSuccess);

        await RemoveAssignmentAsync(member, roles[2].Id);
        var revoked = await AssistantCompanyChoicePolicy.ResolveAsync(history, old, selection, Ct);
        Assert.True(revoked.IsFailure);
        Assert.Equal(AssistantErrors.QuickQueryNotAvailable.Code, revoked.Error.Code);
        var recent = old with { Id = Guid.NewGuid(), Choices = old.Choices.Take(2).ToArray() };
        var first = await history.FilterHistoryLinksAsync([old], Ct);
        var last = await history.FilterHistoryLinksAsync([recent], Ct);
        Assert.Null(Assert.Single(first.Value).Choices);
        Assert.Equal(recent.Choices, Assert.Single(last.Value).Choices);
        var together = await history.FilterHistoryLinksAsync([old, recent], Ct);
        Assert.Null(together.Value[0].Choices);
        Assert.Equal(recent.Choices, together.Value[1].Choices);
    }

    [Fact]
    public async Task Company_member_count_preserves_the_two_choices_until_the_person_selects_one()
    {
        using var owner = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var tenant = await OrganizationJourney.StageAsync(factory, account, "Consulta de miembros", Ct);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, tenant);
        var north = await OrganizationJourney.CreateCompanyAsync(owner, "Delta Norte", Ct);
        var south = await OrganizationJourney.CreateCompanyAsync(owner, "Delta Sur", Ct);
        await AssistantTestData.EnableAsync(factory, tenant);
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<ICurrentUser>(new Actor(account.UserId, Access.Business)))));
        using var scope = host.Services.CreateScope();
        var provider = scope.ServiceProvider;
        provider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        await AssistantExecutionActorTests.AcceptNoticeAsync(provider);
        var tool = provider.GetRequiredService<AssistantTurnToolBuilder>();
        const string key = "org_company_members";
        var result = await tool.ExecuteAsync(key, Args(new { page = 1, pageSize = 10 }), null, false, Ct);
        Assert.True(result.IsSuccess, result.Error.Code);
        var choices = result.Value.Choices;
        Assert.NotNull(choices);
        Assert.Equal([north, south], choices.Select(item => Guid.Parse(item.Id)));
        Assert.Equal(["Delta Norte", "Delta Sur"], choices.Select(item => item.Label));
        Assert.True(result.Value.Requirement?.CompanyIds?.SetEquals([north, south]));
        var context = AssistantMessageContextStorage.MergeReply(null, null, result.Value.QueryKey, choices);
        Assert.Equal(choices, AssistantMessageContextStorage.TryReadReply(context)?.Choices);

        var history = provider.GetRequiredService<AssistantConversationPolicy>();
        var reply = new AssistantMessageResponse(Guid.NewGuid(), AssistantMessageRole.Assistant, "¿De cuál?",
            AssistantMessageStatus.Complete, provider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, 1, [], [], null)
        {
            Choices = choices,
        };
        var orphan = await history.FilterHistoryLinksAsync([reply], Ct);
        Assert.Null(Assert.Single(orphan.Value).Choices);
        var valid = reply with { ChoiceQuery = AssistantMessageContextStorage.TryReadReply(context)?.ChoiceQuery };
        var visible = await history.FilterHistoryLinksAsync([valid], Ct);
        Assert.Equal(choices, Assert.Single(visible.Value).Choices);
        var unknown = await history.FilterHistoryLinksAsync([valid with { ChoiceQuery = key + "@99" }], Ct);
        Assert.Null(Assert.Single(unknown.Value).Choices);

        var selected = await tool.ExecuteAsync(key, Args(new { companyId = choices[0].Id, page = 1, pageSize = 10 }), null, false, Ct);
        Assert.True(selected.IsSuccess, selected.Error.Code);
        Assert.Null(selected.Value.Choices);
        Assert.True(selected.Value.Requirement?.CompanyIds?.SetEquals([north]));
    }
}
