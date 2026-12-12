using System.Text.Json;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static partial class FormPdfDesignPolicy
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public const int MaxSignatures = 3;

    public static FormPdfDesign Default(string name, IReadOnlyList<FormDraftQuestion> questions) => new(name, FormPdfStyle.Classic, null,
        true, [new FormPdfSection(null, [.. questions.Where(question => question.RowsOf is null).Select(question => question.FieldId)])],
        false, false, [], null);
    public static string Write(FormPdfDesign design) => JsonSerializer.Serialize(design, Json);
    public static FormPdfDesign Read(FormPdfDesignRevision revision) =>
        JsonSerializer.Deserialize<FormPdfDesign>(revision.DesignJson, Json)
        ?? throw new InvalidOperationException("The sealed PDF design is missing.");

    public static Result<FormPdfDesign> Normalize(FormPdfDesign? design)
    {
        if (design is null || !Enum.IsDefined(design.Style)
            || design.Signatures is null || design.Signatures.Count > MaxSignatures
            || design.Sections is null || design.Sections.Count > FormDraft.MaxTitles
            || design.Sections.Any(section => section is null || section.FieldIds is null || section.FieldIds.Count > FormDraft.MaxQuestions + 1))
            return FieldErrors.On(FormPdfDesignErrors.Invalid, "design");

        var name = TextNormalizer.CleanName(design.Name);
        var color = TextNormalizer.Clean(design.Color);
        var footer = TextNormalizer.Clean(design.Footer);
        var signatures = design.Signatures.Select(TextNormalizer.CleanName).ToArray();
        var sections = design.Sections.Select(section => section with { Title = TextNormalizer.CleanName(section.Title) }).ToArray();
        if (name is null or { Length: > TextLimits.OrganizationName } || color is not null && !HexColor().IsMatch(color)
            || footer?.Length > TextLimits.Description || signatures.Any(signature => signature is null or { Length: > TextLimits.ShortName })
            || sections.Any(section => section.Title?.Length > TextLimits.ShortName))
            return FieldErrors.On(FormPdfDesignErrors.Invalid, "design");

        return design with { Name = name, Color = color?.ToUpperInvariant(), Footer = footer, Signatures = [.. signatures.OfType<string>()], Sections = sections };
    }

    public static bool HasKnownFields(FormPdfDesign design, IReadOnlyList<FormDraftQuestion> questions)
    {
        var known = questions.Where(question => question.RowsOf is null).Select(question => question.FieldId).ToHashSet();
        var selected = design.Sections.SelectMany(section => section.FieldIds).ToArray();
        return selected.All(known.Contains) && selected.Distinct().Count() == selected.Length;
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex HexColor();
}
