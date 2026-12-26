using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms.FormFolderTestData;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>Dónde queda la copia de una plantilla parecida a un documento (E26): las mismas reglas que desde la biblioteca.</summary>
public sealed partial class FormDocumentAuthoringTests
{
    [Fact]
    public async Task A_copy_made_from_a_document_lands_in_the_chosen_folder_or_in_the_one_of_its_standard()
    {
        var author = new DocumentAuthor();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IStructuredInboxAccess>().AddSingleton<IStructuredInboxAccess>(new InboxAccess());
            services.RemoveAll<IStructuredDocumentAuthor>().AddSingleton<IStructuredDocumentAuthor>(author);
        }));
        var (browser, tenant, owner) = await FormsTestData.BusinessAsync(factory, host, "Carpeta desde un documento");
        using var client = browser;
        await EnableAssistantAsync(tenant);
        var (templateId, standardId) = await SeedPublishedTemplatesAsync(factory, owner);
        var folderId = IdOf(await CreateFolderAsync(client, "Compras"));

        var chosen = await CopyFromDocumentAsync(client, tenant, owner, author, templateId, folderId, "Copia elegida", "CEL");
        var chosenId = await CreatedIdAsync(chosen.Response);
        Assert.Equal([folderId], FolderIdsOf(await AssignedAsync(client, FormPath(chosenId))));

        var standard = await CopyFromDocumentAsync(client, tenant, owner, author, standardId, null, "Copia de un estándar", "CES");
        var standardFormId = await CreatedIdAsync(standard.Response);
        var systemFolderId = Assert.Single(FolderIdsOf(await AssignedAsync(client, FormPath(standardFormId))));
        Assert.Equal("arca", (await DetailAsync(client, systemFolderId)).GetProperty("systemKey").GetString());

        // Una carpeta que ya no está no deja un formulario suelto: el documento sigue sin resolver y se puede volver a elegir.
        var refused = await CopyFromDocumentAsync(client, tenant, owner, author, templateId, Guid.NewGuid(), "Copia corregida", "CCO");
        using (refused.Response) await AssertProblemAsync(refused.Response, HttpStatusCode.NotFound, FormFolderErrors.NotFoundCode);
        var retried = await PostCopyAsync(client, refused.Source, refused.Proposal, templateId, folderId, "Copia corregida", "CCO");
        Assert.Equal([folderId], FolderIdsOf(await AssignedAsync(client, FormPath(await CreatedIdAsync(retried)))));
    }

    private async Task RecordDocumentFolderErrorsAsync(HttpClient client, Guid tenant, Guid owner, DocumentAuthor author,
        ContractExampleRecorder contract)
    {
        var (templateId, standardId) = await SeedPublishedTemplatesAsync(factory, owner);
        var clashingId = await PublishTemplateAsync(factory, owner, "Plantilla Nexo", "PNX", "nexo");
        var folderId = IdOf(await CreateFolderAsync(client, "Compras"));
        await SeedSystemFolderAsync(factory, tenant, "Nexo", "otra");

        await ProblemAsync(templateId, Guid.NewGuid(), "La carpeta elegida para la copia ya no está", HttpStatusCode.NotFound,
            FormFolderErrors.NotFound);
        await ProblemAsync(standardId, folderId, "La copia de un estándar solo va a su carpeta del sistema", HttpStatusCode.Conflict,
            FormFolderErrors.SystemDestinationRequired);
        await ProblemAsync(clashingId, null, "Otra carpeta del sistema tiene el nombre de la de este estándar", HttpStatusCode.Conflict,
            FormFolderErrors.NameTaken);
        await SeedManyFoldersAsync(factory, tenant, FormFolder.MaxPerOrganization - 2);
        await ProblemAsync(standardId, null, "No queda lugar para crear la carpeta del estándar", HttpStatusCode.Conflict,
            FormFolderErrors.LimitReached);

        async Task ProblemAsync(Guid template, Guid? folder, string name, HttpStatusCode status, Error error)
        {
            var copy = await CopyFromDocumentAsync(client, tenant, owner, author, template, folder, "Copia de acta", "CDA");
            await RecordProblemAsync(contract, name, "POST", DocumentDraft, Task.FromResult(copy.Response), status, error);
        }
    }

    /// <summary>Un documento nuevo al que la IA le propone esa plantilla, y el pedido de copiarla con ese destino.</summary>
    private async Task<(Guid Source, Guid Proposal, HttpResponseMessage Response)> CopyFromDocumentAsync(HttpClient client, Guid tenant,
        Guid owner, DocumentAuthor author, Guid templateId, Guid? folderId, string name, string prefix)
    {
        author.SimilarTemplateId = templateId;
        var source = await SeedAsync(tenant, owner);
        var proposal = await ProposeAsync(client, source);
        return (source, proposal, await PostCopyAsync(client, source, proposal, templateId, folderId, name, prefix));
    }

    private static Task<HttpResponseMessage> PostCopyAsync(HttpClient client, Guid source, Guid proposal, Guid templateId, Guid? folderId,
        string name, string prefix) => FormsTestData.PostIdempotentAsync(client, Route(source) + "/form-drafts",
            new { ProposalId = proposal, TemplateId = templateId, Name = name, Prefix = prefix, FolderId = folderId });
}
