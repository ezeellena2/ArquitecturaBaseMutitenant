using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormActionExecutionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Personal_approval_summary_respects_the_full_chain_of_corrections(bool mayDecide)
    {
        var (sender, tenant, creator) = await FormsTestData.BusinessAsync(factory, "Consultas tras dos correcciones");
        using var owner = sender;
        await using var replica = factory.WithWebHostBuilder(_ => { });
        using var previousEditor = FormsTestData.Client(factory);
        using var finalEditor = replica.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var independent = replica.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var roleId = await AssignCorrectionRoleAsync(tenant, replica, previousEditor, finalEditor, independent);
        var form = await PrepareCaptureAsync(factory.Services, tenant, creator,
            [new(FormRuleEvent.Received, [], [new(FormRuleActionKind.RequestApproval) { RoleId = roleId, SubmitterMayDecide = mayDecide }])]);
        var submitted = await SubmitFromWebAsync(owner, form);
        var edited = await CorrectForApprovalAsync(previousEditor, form, submitted, "Primera corrección");
        var current = await CorrectForApprovalAsync(finalEditor, form, edited, "Corrección final");
        var job = Assert.Single(await ActionsAsync(factory.Services, tenant, current));
        await DeliverAsync(factory.Services, tenant, job.Id);

        var editors = await InTenantAsync(factory.Services, tenant, provider =>
            provider.GetRequiredService<ApplicationDbContext>().Set<FormRecord>().AsNoTracking()
                .Where(row => row.Id == edited || row.Id == current)
                .Select(row => row.CorrectedByUserId).ToArrayAsync(Ct));
        Assert.Equal(2, editors.Distinct().Count());
        var reads = new FormApprovalReadTests(factory);
        foreach (var editor in editors)
        {
            var result = await reads.AskAsync(editor!.Value, tenant, "my_approvals");
            Assert.Equal(mayDecide ? 1 : 0, result.GetProperty("items").GetArrayLength());
            Assert.Equal(mayDecide, result.GetProperty("oldestNumber").GetString() is not null);
        }
    }
}
