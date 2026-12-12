using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormPdfIssuer(FormPdfContentBuilder content, IFormPdfRenderer renderer, IFileIntake intake)
{
    public async Task<(IReadOnlyList<(string Culture, VerifiedFile File)> Files, bool HasLocation)> IssueAsync(FormPdfRecord record,
        IReadOnlyList<string> cultures, bool includeLocation, CancellationToken ct)
    {
        var photos = await content.ReadPhotosAsync(record, ct);
        var name = FormPdfFieldsPolicy.FileName(record.Number + " - " + record.Design.Name);
        var declared = new DeclaredFile(name, FileMediaTypes.Pdf);
        var candidates = new List<(string Culture, VerifiedFile File)>(cultures.Count);
        var hasLocation = false;
        try
        {
            foreach (var culture in cultures)
            {
                var model = await content.BuildAsync(record, culture, photos, includeLocation, ct);
                hasLocation |= model.Sections.SelectMany(section => section.Fields).Any(field => field.Link is not null);
                await using var stream = renderer.Render(model, ct);
                var file = await intake.IntakeAsync(FormPdfFileUseContributor.Use, stream, declared,
                    StructuredAnswerRules.MaxFileBytesPerResponse, ct);
                if (file.File is null) break;
                candidates.Add((culture, file.File));
            }
            return (candidates, hasLocation);
        }
        catch
        {
            await CloseAsync(candidates, confirm: false);
            throw;
        }
    }

    public async Task CloseAsync(IReadOnlyList<(string Culture, VerifiedFile File)> candidates, bool confirm)
    {
        foreach (var candidate in candidates)
        {
            if (confirm) await intake.ConfirmAsync(candidate.File, CancellationToken.None);
            else await intake.DiscardAsync(candidate.File, CancellationToken.None);
        }
    }
}
