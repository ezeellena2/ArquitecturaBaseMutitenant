using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

internal sealed record FormPdfRecord(FormPdfDesign Design, FormPdfOrganization? Organization, string Number, DateTime SubmittedAtUtc,
    string TimeZoneId, IReadOnlyList<FormDraftQuestion> Questions, IReadOnlyDictionary<Guid, FormRecordValueResponse?> Values,
    IReadOnlyDictionary<Guid, FormRecordCatalogSummaryRow> Catalogs, string? Approver)
{
    public Guid? RecordId { get; init; }

    public override string ToString() => nameof(FormPdfRecord);
}

public sealed record FormPdfOrganization(string Name, byte[]? Logo, string? LogoType, string? Contact)
{
    public override string ToString() => nameof(FormPdfOrganization);
}

public sealed record FormPdfContent(string Title, string? Subtitle, FormPdfDesign Design, FormPdfOrganization? Organization,
    IReadOnlyList<FormPdfContentSection> Sections, string? Approver)
{
    public override string ToString() => nameof(FormPdfContent);
}

public sealed record FormPdfContentSection(string? Title, IReadOnlyList<FormPdfField> Fields)
{
    public override string ToString() => nameof(FormPdfContentSection);
}

public sealed record FormPdfField(string Label, IReadOnlyList<string> Values, FormPdfTable? Table = null,
    IReadOnlyList<byte[]>? Images = null, FormPdfLink? Link = null)
{
    public override string ToString() => nameof(FormPdfField);
}

public sealed record FormPdfTable(IReadOnlyList<string> Headings, IReadOnlyList<IReadOnlyList<string>> Rows)
{
    public override string ToString() => nameof(FormPdfTable);
}

public sealed record FormPdfLink(Uri Address, string Label)
{
    public override string ToString() => nameof(FormPdfLink);
}
