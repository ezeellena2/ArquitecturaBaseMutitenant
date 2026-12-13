using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

public sealed partial class RouteIsolationMatrixTests
{
    private const string DocumentRoot = DefinitionsRoot + "/documents";
    private const string DocumentRoute = DocumentRoot + "/{id:guid}";

    private static void AddDocumentCases(Dictionary<string, RouteCase> cases)
    {
        foreach (var tail in new[] { "", "/content" })
            cases["GET " + DocumentRoute + tail] = Foreign(w => Business($"{DocumentRoot}/{w.B("forms.document")}{tail}"));
        cases["PUT " + DocumentRoute] = Foreign(w => Business($"{DocumentRoot}/{w.B("forms.document")}",
            new { version = 1, values = new Dictionary<Guid, string> { [w.B("forms.entry-field")] = "Corregido" } }));
        cases["POST " + DocumentRoute + "/reading"] = Foreign(w => Business($"{DocumentRoot}/{w.B("forms.document")}/reading",
            new { version = 1, formId = w.A("forms.definition") }));
        foreach (var tail in new[] { "/discard", "/record", "/reopen" })
            cases["POST " + DocumentRoute + tail] = Foreign(w => Business($"{DocumentRoot}/{w.B("forms.document")}{tail}", new { version = 1 }));
        cases["POST " + DocumentRoute + "/form-proposal"] = Foreign(w => Business($"{DocumentRoot}/{w.B("forms.document")}/form-proposal"));
        cases["POST " + DocumentRoute + "/form-drafts"] = Foreign(w => Business($"{DocumentRoot}/{w.B("forms.document")}/form-drafts",
            new { proposalId = w.B("forms.document") }));
        foreach (var tail in new[] { "/reading/examples", "/reading/stats" })
            cases["GET " + DefinitionsRoot + "/{id:guid}" + tail] = Foreign(w => Business($"{DefinitionsRoot}/{w.B("forms.definition")}{tail}"));
    }

    private static async Task SeedDocumentCasesAsync(World world)
    {
        var own = await SeedAsync(world.OrganizationA, world.OwnerA.UserId, "Documento de la organización A");
        world.Own["forms.document"] = own;
        world.Foreign["forms.document"] = await SeedAsync(world.OrganizationB, world.OwnerB.UserId, world.OrganizationMark);
        world.OpenDoors.Add((Caller.Business, $"{DocumentRoot}/{own:D}"));
        world.SeededTables.Add("tenant.FormDocuments");

        async Task<Guid> SeedAsync(Guid tenantId, Guid memberId, string name)
        {
            using var scope = world.Factory.Services.CreateScope();
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var clock = services.GetRequiredService<TimeProvider>();
            var now = clock.GetUtcNow().UtcDateTime;
            var stored = StoredFile.Create(new StoredFileData(FormDocument.FileUse, Guid.NewGuid().ToString("N"), null,
                name + ".pdf", "application/pdf", 16, new string('a', 64), null, null), now);
            var document = FormDocument.Receive(stored.Id, Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Internal, memberId, null, now);
            var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                services.GetRequiredService<ApplicationDbContext>().AddRange(stored, document,
                    StoredFileLink.Create(stored.Id, FormDocument.FileUse, document.Id));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(result.IsSuccess, result.Error.Code);
            return document.Id;
        }
    }
}
