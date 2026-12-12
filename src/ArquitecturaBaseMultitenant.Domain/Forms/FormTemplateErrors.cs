using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public static class FormTemplateErrors
{
    public static readonly Error NotFound = Error.NotFound("Forms.Template.NotFound", "We couldn't find the template.");
    public static readonly Error Incomplete = Error.Validation("Forms.Template.Incomplete", "Fill in this field to publish.");
    public static readonly Error Invalid = Error.Validation("Forms.Template.Invalid", "This field doesn't meet the template rules.");
    public static readonly Error ChannelIssues = Error.Validation("Forms.Template.ChannelIssues", "WhatsApp doesn't support some questions as they are.");
    public static readonly Error NothingToPublish = Error.Conflict("Forms.Template.NothingToPublish", "There are no changes to publish.");
    public static readonly Error NotPublished = Error.Conflict("Forms.Template.NotPublished", "The template isn't published.");
    public static readonly Error ReasonRequired = Error.Validation("Forms.Template.ReasonRequired", "Enter the reason.");
    public static readonly Error CatalogPermissionRequired = Error.Forbidden("Forms.Template.CatalogPermissionRequired", "To use this template you need to manage catalogs.");
}

public static class FormTemplateCategoryErrors
{
    public static readonly Error NotFound = Error.NotFound("Forms.TemplateCategory.NotFound", "We couldn't find the category.");
    public static readonly Error InUse = Error.Conflict("Forms.TemplateCategory.InUse", "The category has templates and can't be deleted.");
    public static readonly Error MoveOutOfRange = Error.Conflict("Forms.TemplateCategory.MoveOutOfRange", "The category is already at that end.");
}
