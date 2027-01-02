using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Services.Branding;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Lee, guarda por revisiones y muestra un ejemplo del diseño del PDF de un formulario.</summary>
internal sealed class FormPdfDesignService(IFormPdfDesignRepository revisions, IFormPublicationRepository publications, IFormReader forms,
    FormRuleAccessGuard access, OrganizationLetterheadBuilder organizations, FormPdfPreviewIssuer preview,
    IUnitOfWork unitOfWork, TimeProvider clock, ILogger<FormPdfDesignService> logger) : IFormPdfDesignService
{
    public Task<Result<FormPdfDesignResponse>> GetAsync(Guid formId, CancellationToken ct) =>
        OperationLog.RunAsync<FormPdfDesignResponse>(logger, clock, "ReadFormPdfDesign", async () =>
        {
            var allowed = await access.CheckAsync(ct);
            if (allowed.IsFailure) return allowed.Error;
            if (await forms.FindAsync(formId, ct) is not { } form) return FormDefinitionErrors.NotFound;
            var current = await revisions.FindCurrentAsync(formId, ct);
            var design = current is null ? FormPdfDesignPolicy.Default(form.Name, await ReadQuestionsAsync(form, ct))
                : FormPdfDesignPolicy.Read(current);
            var organization = ToResponse(await organizations.BuildAsync(ct));
            allowed = await access.CheckAsync(ct);
            if (allowed.IsFailure) return allowed.Error;
            return new FormPdfDesignResponse(design, current?.Revision ?? 0, organization);
        });

    public Task<Result<FormRuleRevisionUpdatedResponse>> UpdateAsync(Guid formId, int revision, FormPdfDesign? design, CancellationToken ct) =>
        OperationLog.RunAsync<FormRuleRevisionUpdatedResponse>(logger, clock, "SaveFormPdfDesign", async () =>
        {
            if (revision < 0) return FieldErrors.On(FormPdfDesignErrors.Invalid, "revision");
            var normalized = FormPdfDesignPolicy.Normalize(design);
            if (normalized.IsFailure) return normalized.Error;
            var allowed = await access.CheckAsync(ct);
            if (allowed.IsFailure) return allowed.Error;
            return await unitOfWork.ExecuteInTransactionAsync(token => SaveAsync(formId, revision, normalized.Value, token),
                CommitPolicy.OnSuccess, ct);
        });

    public Task<Result<StoredFileResponse>> PreviewAsync(Guid formId, FormPdfDesign? design, CancellationToken ct) =>
        OperationLog.RunAsync<StoredFileResponse>(logger, clock, "PreviewFormPdfDesign", async () =>
        {
            var normalized = FormPdfDesignPolicy.Normalize(design);
            if (normalized.IsFailure) return normalized.Error;
            var allowed = await access.CheckAsync(ct);
            if (allowed.IsFailure) return allowed.Error;
            if (await forms.FindAsync(formId, ct) is not { } form) return FormDefinitionErrors.NotFound;
            var questions = await ReadQuestionsAsync(form, ct);
            if (!FormPdfDesignPolicy.HasKnownFields(normalized.Value, questions)) return UnknownFields();
            var response = await preview.IssueAsync(normalized.Value, questions, ct);
            try
            {
                allowed = await access.CheckAsync(ct);
                if (allowed.IsSuccess) return response;
            }
            catch
            {
                await response.Content.DisposeAsync();
                throw;
            }
            await response.Content.DisposeAsync();
            return allowed.Error;
        });

    private async Task<Result<FormRuleRevisionUpdatedResponse>> SaveAsync(Guid formId, int revision, FormPdfDesign design,
        CancellationToken ct)
    {
        var state = await publications.LockStateAsync(formId, ct);
        var allowed = await access.CheckAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        if (state is null || await forms.FindAsync(formId, ct) is not { } form) return FormDefinitionErrors.NotFound;
        var previous = await revisions.FindCurrentAsync(formId, ct);
        if ((previous?.Revision ?? 0) != revision) return RequestErrors.ConcurrencyConflict;
        var questions = await ReadQuestionsAsync(form, ct);
        if (!FormPdfDesignPolicy.HasKnownFields(design, questions)) return UnknownFields();
        var json = FormPdfDesignPolicy.Write(design);
        if (json == FormPdfDesignPolicy.Write(previous is null ? FormPdfDesignPolicy.Default(form.Name, questions) : FormPdfDesignPolicy.Read(previous)))
            return new FormRuleRevisionUpdatedResponse(revision);
        var next = FormPdfDesignRevision.Seal(formId, checked(revision + 1), json, allowed.Value, clock.GetUtcNow().UtcDateTime);
        revisions.Add(next);
        state.ActivatePdfDesign(next.Id);
        return new FormRuleRevisionUpdatedResponse(next.Revision);
    }

    private async Task<IReadOnlyList<FormDraftQuestion>> ReadQuestionsAsync(FormStoredDetailRow form, CancellationToken ct) =>
        form.ActiveVersion is { } active && await forms.FindPublishedVersionAsync(form.Id, active.Id, ct) is { } snapshot
            ? FormDraft.QuestionsFromJson(snapshot.QuestionsJson) : FormDraft.FromJson(form.DraftJson).Questions;

    private static FormPdfOrganizationResponse ToResponse(OrganizationLetterhead organization) => new(organization.Name,
        organization.Logo is { Content: var logo } ? $"data:{logo.MediaType};base64,{Convert.ToBase64String(logo.Bytes)}" : null,
        organization.Contact, organization.Logo?.Plate, organization.Color);

    private static ValidationError UnknownFields() => FieldErrors.On(FormPdfDesignErrors.Invalid, "design.sections");
}
