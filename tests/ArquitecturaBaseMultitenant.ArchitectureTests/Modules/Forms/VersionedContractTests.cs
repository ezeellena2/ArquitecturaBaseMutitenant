using System.Reflection;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

public sealed partial class VersionedContractTests
{
    /// <summary>
    /// Guardar un catálogo, revisar una importación y aplicarla reciben la versión que se leyó y responden la nueva: el detalle
    /// guardado y la revisión la llevan en <c>Version</c>, y aplicar responde <see cref="Application.Models.Common.VersionResponse"/>.
    /// </summary>
    [Fact]
    public void Installed_forms_saves_answer_their_new_version()
    {
        Assert.Equal(typeof(uint), VersionType(typeof(FormCatalogUpdatedResponse), "Version"));
        Assert.Equal(typeof(uint), VersionType(typeof(FormCatalogImportPreviewResponse), "Version"));
        Assert.Equal(typeof(uint), VersionType(typeof(FormDraftUpdatedResponse), "Version"));
        foreach (var name in new[] { nameof(BusinessFormCatalogsController.Update), nameof(BusinessFormCatalogsController.PreviewImport),
                     nameof(BusinessFormCatalogsController.ApplyImport) })
        {
            var action = typeof(BusinessFormCatalogsController).GetMethod(name)!;
            Assert.True(IsVersionedSave(action), name);
            Assert.True(AnswersTheNewVersion(action), name);
        }

        var draftAction = typeof(BusinessFormsController).GetMethod(nameof(BusinessFormsController.UpdateDraft))!;
        Assert.True(IsVersionedSave(draftAction), nameof(BusinessFormsController.UpdateDraft));
        Assert.True(AnswersTheNewVersion(draftAction), nameof(BusinessFormsController.UpdateDraft));
    }

    /// <summary>
    /// El ciclo de vida (E17): borrar recibe la <c>version</c> del borrador en la query y responde 204, porque el formulario deja de
    /// existir; dar de baja no la lleva, porque la protege el estado bajo su bloqueo (T7), y copiar crea, sin versión de nadie.
    /// </summary>
    [Fact]
    public void Deleting_a_form_takes_its_version_and_deactivating_or_copying_does_not()
    {
        var controller = typeof(BusinessFormsController);
        var remove = controller.GetMethod(nameof(BusinessFormsController.Remove))!;
        var version = Assert.Single(remove.GetParameters(), parameter => parameter.Name == "version");
        Assert.Equal(typeof(uint?), version.ParameterType);
        Assert.True(version.IsDefined(typeof(FromQueryAttribute)));
        Assert.Contains(remove.GetCustomAttributes<ProducesResponseTypeAttribute>(), attribute => attribute.StatusCode == StatusCodes.Status204NoContent);

        Assert.Equal([typeof(Guid), typeof(CancellationToken)],
            controller.GetMethod(nameof(BusinessFormsController.Deactivate))!.GetParameters().Select(parameter => parameter.ParameterType));
        Assert.False(HasVersion(typeof(CopyFormHttpRequest)));
        Assert.False(IsVersionedSave(controller.GetMethod(nameof(BusinessFormsController.Copy))!));
    }
}
