using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormFilePublicationPolicy(IFileStorageStatus storage, IStructuredFormChannel channel)
{
    public Error? CheckAttachments(FormDraft draft)
    {
        var count = draft.Questions.Sum(question => question.MaxFiles ?? 0);
        if (count > FormFileLimits.MaxFilesPerResponse) return FormDraftErrors.TooManyFiles(count);
        return count > 0 && !storage.IsConfigured ? FormPublicationErrors.FilesUnavailable : null;
    }

    public StructuredFormCheck CheckChannel(StructuredFormVersion version) => channel.Check(version);
}
