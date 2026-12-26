namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public static class ForeignKeys
{
    public const string FormTemplateCategory = "FK_FormTemplates_FormTemplateCategories_CategoryId";
    public const string FormTemplatePublishedCategory = "FK_FormTemplates_FormTemplateCategories_PublishedCategoryId";
    public const string FormFolderParent = "FK_FormFolders_Parent";
}
