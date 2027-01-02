using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Una pregunta del formulario que una regla puede mirar.</summary>
public sealed record FormRuleQuestionResponse(Guid FieldId, FormQuestionType Type, string Label, Guid? RowsOf)
{
    public IReadOnlyList<FormRuleQuestionChoiceResponse>? Choices { get; init; }
    public bool? HasCatalogOptions { get; init; }
    public bool? ContactCatalog { get; init; }
}

public sealed record FormRuleQuestionChoiceResponse(Guid ChoiceId, string Label);

public sealed record FormRuleQuestionOptionResponse(Guid Id, string Label);

public sealed record FormRulesResponse(string Name, int Revision, IReadOnlyList<FormRule> Rules,
    IReadOnlyList<FormRuleQuestionResponse> Questions, FormRuleSelectedOptionsResponse SelectedOptions, bool HasPublishedVersion)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<FormTemplateRule>? SuggestedRules { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ConversationQuotaResponse? ConversationQuota { get; init; }
}

public sealed record FormRuleSelectedOptionsResponse(IReadOnlyList<FormRuleRoleOptionResponse> Roles,
    IReadOnlyList<FormRuleMemberOptionResponse> Members, IReadOnlyList<FormRuleTemplateOptionResponse> Templates,
    IReadOnlyList<FormRuleSelectedQuestionOptionResponse> QuestionOptions);

public sealed record FormRuleSelectedQuestionOptionResponse(Guid FieldId, Guid Id, string Label, bool Available);

public sealed record FormRuleRevisionResponse(int Revision, DateTime SavedAtUtc, string SavedBy);

public sealed record FormRuleRevisionUpdatedResponse(int Revision);

public sealed record FormRuleRoleOptionResponse(Guid Id, string Name);

public sealed record FormRuleMemberOptionResponse(Guid UserId, string Name);

public sealed record FormRuleTemplateOptionResponse(Guid Id, string Name, string Language, bool DocumentHeader,
    IReadOnlyList<FormRuleTemplateVariableResponse> Variables);

public sealed record FormRuleTemplateVariableResponse(string Label);

public enum FormPdfStyle { Classic, Modern, Compact }

public sealed record FormPdfDesign(string Name, FormPdfStyle Style, string? Color, bool IncludeOrganizationHeader,
    IReadOnlyList<FormPdfSection> Sections, bool IncludePhotos, bool IncludeApprover,
    IReadOnlyList<string> Signatures, string? Footer)
{
    /// <summary>Usa el color principal de la marca al armar cada PDF. <see cref="Color"/> vacío sigue siendo el del sistema.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UseBrandColor { get; init; }
}

public sealed record FormPdfSection(string? Title, IReadOnlyList<Guid> FieldIds);

/// <summary>El membrete para la vista previa del diseño. <paramref name="Color"/> es el de la marca, si eligió uno.</summary>
public sealed record FormPdfOrganizationResponse(string Name, string? LogoDataUri, string? Contact, string? LogoPlate, string? Color);

public sealed record FormPdfDesignResponse(FormPdfDesign Design, int Revision, FormPdfOrganizationResponse Organization);

public enum FormApprovalDecision { Approve, Reject }

public sealed record PendingFormApprovalsResponse(Guid Id, string Name, int Pending)
{
    public IReadOnlyList<FormFolderBadge> Folders { get; init; } = [];
    public int FolderCount { get; init; }
}

public sealed record FormApprovalItemResponse(Guid TaskId, Guid RecordId, string DisplayNumber, DateTime SubmittedAtUtc,
    string RoleName, [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] FormApprovalRespondentResponse? Respondent);

public sealed record FormApprovalDetailResponse(Guid TaskId, Guid RecordId, string DisplayNumber, DateTime SubmittedAtUtc,
    string RoleName, [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] FormApprovalRespondentResponse? Respondent,
    uint Version, bool ReasonRequired, string FormName);

public sealed record FormApprovalRespondentResponse(FormRespondentKind Kind, string? Name);

public sealed record FormApprovalContinuationResponse(IReadOnlyList<FormApprovalItemResponse> Items, int Position, int Total);

public sealed record FormApprovalDecisionResponse(uint Version, FormRecordState State);

public sealed record FormWorkflowActorResponse(string Name, DateTime AtUtc);

public sealed record FormWorkflowApprovalResponse(Guid TaskId, FormApprovalState State, string RoleName, DateTime RequestedAtUtc,
    bool CanDecide, bool ReasonRequired, FormWorkflowActorResponse? DecidedBy,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Reason);

public enum FormWorkflowMoment { Received, Approval, Approved, Rejected, Corrected, Voided }

public enum FormWorkflowActivityKind { Action, Decision, Correction, Void, DocumentPass }

public sealed record FormExecutionLastRequestResponse(FormExecutionLastRequestKind Kind, string By, DateTime AtUtc);

public sealed record FormExecutionReviewResponse(string By, DateTime AtUtc);

public sealed record FormWorkflowRecipientResponse(Guid Id, Guid ExecutionId, FormActionRecipientKind Kind, FormActionRecipientChannel Channel,
    string? Name, string? Address, FormActionRecipientState State, string? FailureCode,
    FormExecutionReviewResponse? Review, bool CanRetry, uint Version)
{
    public override string ToString() => nameof(FormWorkflowRecipientResponse);
}

public sealed record FormWorkflowActivityResponse(FormWorkflowMoment Moment, DateTime AtUtc, FormWorkflowActivityKind Kind,
    string? Actor, string? Reason, Guid? ExecutionId, FormRuleActionKind? ActionKind, FormActionExecutionState? State,
    string? FailureCode, bool CanRetry, uint? Version, FormExecutionLastRequestResponse? LastRequest,
    IReadOnlyList<FormWorkflowRecipientResponse> Recipients, Guid? DocumentId, string? RoleName);

public sealed record FormWorkflowPdfResponse(DateTime CreatedAtUtc);

public sealed record FormWorkflowDeliveryEventResponse(Guid Id, FormActionDeliveryEventKind Kind, FormWorkflowMoment Moment,
    Guid ExecutionId, Guid? RecipientId, string By, DateTime AtUtc);

public sealed record FormRecordWorkflowResponse(int? RuleRevision, FormWorkflowApprovalResponse? Approval,
    IReadOnlyList<FormWorkflowActivityResponse> Activity, FormWorkflowPdfResponse? Pdf)
{
    public CursorResult<FormWorkflowDeliveryEventResponse>? DeliveryHistory { get; init; }
}

public sealed record FormRecordHistoryResponse(Guid Id, DateTime? CorrectedAtUtc, string? CorrectedBy, string? Reason,
    bool Superseded);

public sealed record FormRecordCorrectionResponse(Guid VersionId, int VersionNumber, string Name, string SubmitLabel,
    long MaxFileBytes, IReadOnlyList<FormEntryQuestionResponse> Questions, IReadOnlyList<FormSectionTitleResponse> Titles,
    IReadOnlyDictionary<Guid, FormRecordValueResponse?> Answers, IReadOnlyList<FormRecordItemResponse> Rows,
    IReadOnlyList<StructuredRecordFileResponse> Files, uint Version);

public sealed record FormRecordCorrectedResponse(Guid RecordId, string DisplayNumber, DateTime SubmittedAtUtc,
    IReadOnlyList<FormEntryCalculationResponse> Calculations, uint Version);

public sealed record FormRecordVoidedResponse(string Name, DateTime AtUtc, string Reason);

public sealed record FormOwnRejectionResponse(string? Reason, DateTime AtUtc);
